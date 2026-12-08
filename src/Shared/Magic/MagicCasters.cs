namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::System.Reflection;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.Objects.Alchemy;
    using global::Sims3.Gameplay.Skills;
    using global::Sims3.SimIFace;
    using global::Sims3.UI.Hud;

    internal static class MagicCasters
    {
        [PersistableStatic] internal static List<MagicHands> GeneratedHands;
        private static readonly FieldInfo PurchasedPrice = typeof(GameObject).GetField("mPurchasedPrice", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo CatalogPrice = typeof(GameObject).GetField("mIntPrice", BindingFlags.Instance | BindingFlags.NonPublic);

        internal static bool TryKind(Sim sim, out CasterKind kind)
        {
            kind = CasterKind.Witch;
            if (sim == null || sim.OccultManager == null) return false;
            if (sim.OccultManager.HasOccultType(OccultTypes.Witch)) return true;
            kind = CasterKind.Fairy;
            if (sim.OccultManager.HasOccultType(OccultTypes.Fairy)) return true;
            kind = CasterKind.Genie;
            return sim.OccultManager.HasOccultType(OccultTypes.Genie);
        }

        // True for any Sim carrying the occult, hybrids included, whatever its primary caster kind.
        internal static bool HasOccult(Sim sim, OccultTypes type)
        {
            return sim != null && sim.OccultManager != null && sim.OccultManager.HasOccultType(type);
        }

        internal static bool IsCaster(Sim sim)
        {
            CasterKind kind;
            return TryKind(sim, out kind);
        }

        internal static bool IsInnateCaster(Sim sim)
        {
            CasterKind kind;
            return TryKind(sim, out kind) && kind != CasterKind.Witch;
        }

        internal static SkillNames SkillFor(CasterKind kind)
        {
            return kind == CasterKind.Fairy ? SkillNames.FairyMagic : kind == CasterKind.Genie ? GenieMagicSkill.GenieGuid : SkillNames.Spellcasting;
        }

        internal static int SkillLevel(Sim sim, CasterKind kind)
        {
            if (sim == null || sim.SkillManager == null) return 0;
            if (kind == CasterKind.Genie)
            {
                GenieMagicSkill genie = GeniePower.Read(sim.SimDescription, false);
                return genie == null ? 0 : genie.SkillLevel;
            }
            return Math.Max(0, sim.SkillManager.GetSkillLevel(SkillFor(kind)));
        }

        internal static CastingRules ReadRules(Sim sim)
        {
            CasterKind kind;
            if (!TryKind(sim, out kind)) return new CastingRules(Rank.Novice);
            if (kind == CasterKind.Witch) return CastingContext.ReadRules(sim);
            CastingRules rules = new CastingRules(CastingRules.RankForSkill(SkillLevel(sim, kind)), kind);
            if (kind == CasterKind.Genie) return EnchantmentEffects.ModifyRules(sim, GeniePerks.Apply(sim, rules));
            return EnchantmentEffects.ModifyRules(sim, FairyPower.Apply(sim, rules));
        }

        internal static float RealPower(Sim sim, CastingRules rules)
        {
            if (sim == null || sim.Motives == null) return 0f;
            switch (rules.Caster)
            {
                case CasterKind.Fairy:
                    return FairyPower.Get(sim, rules);
                case CasterKind.Genie:
                    return Math.Min(GeniePower.Get(sim.SimDescription), rules.Capacity);
                default:
                    float minimum = sim.Motives.GetMin(CommodityKind.MagicFatigue);
                    float maximum = sim.Motives.GetMax(CommodityKind.MagicFatigue);
                    return rules.Capacity * CastingRules.PowerFraction(sim.Motives.GetValue(CommodityKind.MagicFatigue), minimum, maximum);
            }
        }

        internal static float AvailablePower(Sim sim, CastingRules rules)
        {
            return rules.Caster == CasterKind.Genie && WishAging.IsSponsor(sim) ? 0f : RealPower(sim, rules);
        }

        internal static float SpendInnate(Sim sim, CastingRules rules, float cost)
        {
            if (rules.Caster == CasterKind.Genie && WishAging.IsSponsor(sim)) return 0f;
            float spent = Math.Min(Math.Max(0f, cost), Math.Max(0f, RealPower(sim, rules)));
            if (spent <= 0f) return 0f;
            if (rules.Caster == CasterKind.Fairy)
            {
                FairyPower.Spend(sim, rules, spent);
            }
            else if (rules.Caster == CasterKind.Genie)
            {
                GeniePower.Change(sim.SimDescription, -spent);
                GeniePerks.Return(sim, rules, spent);
            }
            return spent;
        }

        internal static bool ResolveBacklash(Sim caster, CastingRules rules, MagicSpell spell, float accuracy, bool ability, ref bool succeeded)
        {
            if (!rules.HasBacklash) return !succeeded;
            if (ability && rules.GenieLaw)
            {
                succeeded = true;
                return false;
            }
            bool backlash = RollBacklash(rules, spell, accuracy, succeeded);
            if (!ability) RisingTide.Record(caster, rules, succeeded, backlash);
            if (!backlash) return false;
            succeeded = !ability && rules.Unleashed;
            GeniePerks.AfterBacklash(caster);
            return !GeniePerks.TryRedirect(caster, rules);
        }

        private static bool RollBacklash(CastingRules rules, MagicSpell spell, float accuracy, bool succeeded)
        {
            if (float.IsNaN(accuracy)) return false;
            float success = Math.Max(0f, Math.Min(100f, accuracy));
            float natural = rules.NaturalBacklash(spell, success) / 100f;
            float target = rules.BacklashChance(spell, success) / 100f;
            bool occurs = !succeeded || RandomUtil.RandomChance(rules.ReboundChance(spell));
            if (occurs) return !RandomUtil.RandomChance(natural > target && natural > 0f ? (1f - target / natural) * 100f : 0f);
            return RandomUtil.RandomChance(target > natural && natural < 1f ? (target - natural) / (1f - natural) * 100f : 0f);
        }

        internal static bool NeedsHands(Sim sim)
        {
            if (sim == null || sim.HasBeenDestroyed) return false;
            return IsInnateCaster(sim) || (CastingContext.IsWitch(sim) && CastingContext.HasPracticallyMagic(sim));
        }

        internal static bool EnsureHands(Sim sim)
        {
            if (!NeedsHands(sim) || sim.Inventory == null) return false;
            if (sim.Inventory.FindAll<MagicWand>(false).Count > 0) return true;
            GameObject hands = Sims3.Gameplay.GlobalFunctions.CreateObject("magicHandsLHR", ProductVersion.EP7, Vector3.OutOfWorld, 0,
                Vector3.UnitZ, null, (Simulator.ObjectInitParameters)null) as GameObject;
            if (!(hands is MagicHands))
            {
                if (hands != null) hands.Destroy();
                return false;
            }
            MakeWorthless((MagicHands)hands);
            if (sim.Inventory.TryToAdd(hands))
            {
                if (GeneratedHands == null) GeneratedHands = new List<MagicHands>();
                GeneratedHands.Add((MagicHands)hands);
                return true;
            }
            hands.Destroy();
            return false;
        }

        internal static void UpdateHands(Sim sim)
        {
            if (sim == null || sim.Inventory == null) return;
            if (NeedsHands(sim))
            {
                EnsureHands(sim);
                return;
            }
            if (GeneratedHands == null || GeneratedHands.Count == 0) return;
            foreach (MagicHands hands in sim.Inventory.FindAll<MagicHands>(false))
            {
                if (!GeneratedHands.Contains(hands) || !sim.Inventory.TryToRemove(hands)) continue;
                GeneratedHands.Remove(hands);
                hands.Destroy();
            }
        }

        internal static void UpdateAllHands(Sim[] sims)
        {
            if (GeneratedHands != null) GeneratedHands.RemoveAll(delegate(MagicHands item) { return item == null || item.HasBeenDestroyed; });
            foreach (Sim sim in sims) UpdateHands(sim);
        }

        internal static void MakeWorthless(MagicHands hands)
        {
            PurchasedPrice.SetValue(hands, 0);
            CatalogPrice.SetValue(hands, 0);
        }


        internal static void EnsureSkill(Sim sim)
        {
            CasterKind kind;
            if (TryKind(sim, out kind) && kind == CasterKind.Genie) GeniePower.Read(sim.SimDescription, true);
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::System;

    internal enum CasterKind
    {
        Witch,
        Fairy,
        Genie
    }

    internal abstract class CasterProfile
    {
        internal const int InnateHighestTier = 2;

        internal static readonly CasterProfile Witch = new WitchProfile();
        internal static readonly CasterProfile Fairy = new FairyProfile();
        internal static readonly CasterProfile Genie = new GenieProfile();

        internal static CasterProfile For(CasterKind kind)
        {
            switch (kind)
            {
                case CasterKind.Fairy: return Fairy;
                case CasterKind.Genie: return Genie;
                default: return Witch;
            }
        }

        internal abstract float Capacity(Rank rank);

        internal virtual bool Innate { get { return true; } }
        internal virtual float BaseAccuracy { get { return 60f; } }
        internal virtual float InnateAccuracy { get { return 0f; } }
        internal virtual float InnateSpellCost { get { return 1f; } }
        internal virtual int HighestLearnableTier { get { return InnateHighestTier; } }
        internal virtual float RankRegeneration(Rank rank) { return 1f; }
        internal virtual float RankAccuracy(Rank rank) { return 5f * (int)rank; }
        internal virtual float FizzleDuration(Rank rank) { return 1f; }
        internal virtual float EarlyTierDiscount(Rank rank) { return 0f; }
        internal virtual float RankDiscount(Rank rank) { return 0f; }
        internal virtual bool Backlash { get { return false; } }
        internal virtual float ReboundChance(int tier) { return 0f; }
        internal virtual float BacklashFloor(int tier) { return 0f; }
    }

    internal sealed class WitchProfile : CasterProfile
    {
        internal const float NoviceCapacity = 50f;
        internal const float MasterFizzleDuration = 0.80f;
        internal const float ApprenticeDiscount = 0.05f;
        internal const float HighWitchDiscount = 0.05f;

        internal override bool Innate { get { return false; } }
        internal override float BaseAccuracy { get { return 50f; } }
        internal override int HighestLearnableTier { get { return CastingRules.Legendary - 1; } }
        internal override float Capacity(Rank rank) { return NoviceCapacity + 25f * (int)rank; }
        internal override float RankRegeneration(Rank rank) { return rank >= Rank.HighWitch ? 1.15f : rank >= Rank.Adept ? 1.10f : 1f; }
        internal override float FizzleDuration(Rank rank) { return rank >= Rank.Master ? MasterFizzleDuration : 1f; }
        internal override float EarlyTierDiscount(Rank rank) { return rank >= Rank.Apprentice ? ApprenticeDiscount : 0f; }
        internal override float RankDiscount(Rank rank) { return rank == Rank.HighWitch ? HighWitchDiscount : 0f; }
    }

    internal sealed class FairyProfile : CasterProfile
    {
        internal const float InnateAccuracyBonus = 25f;
        internal const float LegacyCapacity = 100f;
        internal const float AccuracyPerRank = 3f;
        private static readonly float[] Capacities = { 50f, 60f, 70f, 80f, 100f };

        internal override float InnateAccuracy { get { return InnateAccuracyBonus; } }
        internal override float Capacity(Rank rank) { return Capacities[Math.Max(0, Math.Min(Capacities.Length - 1, (int)rank))]; }
        internal override float RankAccuracy(Rank rank) { return AccuracyPerRank * Math.Max(0, (int)rank); }
        internal override float RankRegeneration(Rank rank) { return rank >= Rank.HighWitch ? 1.20f : rank >= Rank.Master ? 1.10f : 1f; }
    }

    internal sealed class GenieProfile : CasterProfile
    {
        internal const float FirstRankCapacity = 100f;
        internal const float CapacityPerRank = 50f;
        internal const float BorrowedSpellCost = 1.25f;
        internal const float AccuracyPerRank = 2f;
        private static readonly float[] Rebound = { 0f, 5f, 10f, 15f, 20f };
        private static readonly float[] Floor = { 5f, 8f, 12f, 16f, 20f };

        internal override float InnateSpellCost { get { return BorrowedSpellCost; } }
        internal override bool Backlash { get { return true; } }
        internal override float Capacity(Rank rank) { return FirstRankCapacity + CapacityPerRank * (int)rank; }
        internal override float RankAccuracy(Rank rank) { return AccuracyPerRank * (int)rank; }

        internal override float ReboundChance(int tier)
        {
            return tier >= 0 && tier < Rebound.Length ? Rebound[tier] : 0f;
        }

        internal override float BacklashFloor(int tier)
        {
            return tier >= 0 && tier < Floor.Length ? Floor[tier] : 0f;
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::System.Reflection;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Objects.Alchemy;
    using global::Sims3.Gameplay.Skills;
    using global::Sims3.Gameplay.Socializing;
    using global::Sims3.SimIFace;
    using global::Sims3.UI.Hud;

    internal static class CastingContext
    {
        internal const float NearbyRadius = 10f;
        private const BindingFlags StaticFields = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly Dictionary<Type, FieldInfo> nativeWandFields = new Dictionary<Type, FieldInfo>();
        private static readonly FieldInfo LunarDrain = typeof(MagicWand).GetField("kMoonPhaseMotiveDrainMultiplier", StaticFields);
        private static readonly FieldInfo FamiliarDrain = typeof(MagicWand).GetField("kFamiliarMotiveMultiplier", StaticFields);
        private static readonly FieldInfo HandsDrainField = typeof(MagicHands).GetField("kMotiveDrainMultiplier", StaticFields);

        private static readonly CommodityKind[] Needs =
        {
            CommodityKind.Hunger, CommodityKind.VampireThirst, CommodityKind.Bladder,
            CommodityKind.Energy, CommodityKind.Fun, CommodityKind.Social, CommodityKind.Hygiene
        };

        internal static bool IsWitch(Sim sim) { return MagicCasters.HasOccult(sim, OccultTypes.Witch); }

        internal static CastingRules ReadRules(Sim sim)
        {
            Rank rank;
            PerkRecord record = PerkProgressSource.Witch.ReadGameplay(sim.SimDescription, out rank);
            CastingRules rules = new CastingRules(rank);
            if (record == null)
            {
                return EnchantmentEffects.ModifyRules(sim, rules);
            }

            rules.AllPerks = record.Unrestricted;
            rules.Lessons = record.TierOf("LessonsInTheUnseenArts") > 0;
            rules.Familiar = record.TierOf("FamiliarBond") > 0 && HasFamiliar(sim);
            rules.Hexweaver = record.TierOf("Hexweaver") > 0;
            rules.DarkArts = record.TierOf("DarkArts") > 0;
            rules.InCoven = record.TierOf("ThePowerOfThree") > 0 && HasCoven(sim);
            rules.Ascendancy = record.TierOf("ArcaneAscendancy") > 0;
            rules.OldWays = (rules.AllPerks || !rules.Ascendancy) && record.TierOf("TheOldWays") > 0;
            rules.Eidetic = Math.Min(3, record.TierOf("EideticWitchary"));
            rules.Rest = Math.Min(3, record.TierOf("RestForTheWicked"));
            rules.WitchingHour = record.TierOf("TheWitchingHour") > 0;
            rules.Scapegoat = Math.Min(3, record.TierOf("Scapegoat"));
            return EnchantmentEffects.ModifyRules(sim, rules);
        }

        internal static bool Nearby(Sim caster, Sim other)
        {
            return other != null && caster != other && other.InWorld && !other.HasBeenDestroyed &&
                caster.GetDistanceToObjectSquared(other) <= NearbyRadius * NearbyRadius;
        }

        private static bool HasCoven(Sim sim)
        {
            if (sim.LotCurrent == null)
            {
                return false;
            }

            int count = 0;
            foreach (Sim other in sim.LotCurrent.GetSims())
            {
                if (!Nearby(sim, other) || !IsWitch(other))
                {
                    continue;
                }
                Relationship relationship = Relationship.Get(sim, other, false);
                if (relationship != null && relationship.AreFriends() && ++count == 2)
                {
                    return true;
                }
            }
            return false;
        }

        private static bool HasFamiliar(Sim sim)
        {
            if (sim.LotCurrent == null || sim.BuffManager == null || !sim.BuffManager.HasElement(BuffNames.AnimalFamiliar))
            {
                return false;
            }
            foreach (Sim other in sim.LotCurrent.GetSims())
            {
                if (Nearby(sim, other) && other.SimDescription.IsCat)
                {
                    Relationship relationship = Relationship.Get(sim, other, false);
                    if (relationship != null && relationship.AreFriends())
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        internal static bool HasPracticallyMagic(Sim sim)
        {
            if (!IsWitch(sim))
            {
                return false;
            }
            PerkRecord record = WitchProgressStore.Ledger.ReadCommitted(sim.SimDescription.SimDescriptionId);
            return record != null && record.TierOf("PracticallyMagic") > 0;
        }

        internal static MagicWand EquippedWand(Sim sim)
        {
            SpellcastingSkill skill = sim.SkillManager == null ? null :
                sim.SkillManager.GetElement(SkillNames.Spellcasting) as SpellcastingSkill;
            return MagicWand.GetWandToUse(sim, skill);
        }

        internal static MagicWand WandForAccuracy(Sim sim)
        {
            InteractionInstance interaction = sim.CurrentInteraction;
            WitchSimCast arcanaCast = interaction as WitchSimCast;
            if (arcanaCast != null && arcanaCast.ActiveWand != null)
            {
                return arcanaCast.ActiveWand;
            }
            MagicWand wand = arcanaCast == null ? NativeWand(interaction) : null;
            return wand ?? EquippedWand(sim);
        }

        internal static MagicWand NativeWand(InteractionInstance interaction)
        {
            if (interaction == null)
            {
                return null;
            }
            Type type = interaction.GetType();
            FieldInfo field;
            if (!nativeWandFields.TryGetValue(type, out field))
            {
                for (Type owner = type; owner != null; owner = owner.BaseType)
                {
                    if (owner.DeclaringType == typeof(MagicWand))
                    {
                        field = owner.GetField("mWand", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                        if (field != null && field.FieldType == typeof(MagicWand))
                        {
                            break;
                        }
                        field = null;
                    }
                }
                nativeWandFields.Add(type, field);
            }
            return field == null ? null : field.GetValue(interaction) as MagicWand;
        }

        internal static float SituationalDrain(Sim sim)
        {
            float result = 1f;
            float[] lunar = (float[])LunarDrain.GetValue(null);
            int phase = (int)World.GetLunarPhase();
            if (lunar != null && phase >= 0 && phase < lunar.Length)
            {
                result *= lunar[phase];
            }
            if (sim.BuffManager != null && sim.BuffManager.HasElement(BuffNames.AnimalFamiliar))
            {
                result *= (float)FamiliarDrain.GetValue(null);
            }
            return result;
        }

        internal static float HandsDrain
        {
            get { return (float)HandsDrainField.GetValue(null); }
        }

        internal static float WandBonus(MagicWand wand, bool previewMagicHands)
        {
            if (wand is MagicHands || (wand == null && previewMagicHands))
            {
                return CastingRules.MagicHandsAccuracyBonus;
            }
            if (wand is ElegantWand) return 25f;
            if (wand is IvoryWand || wand is IridescentWand) return 20f;
            if (wand is VerdantWand || wand is CrystalWand) return 15f;
            if (wand is ArgentWand || wand is AzureWand || wand is CrimsonWand) return 10f;
            return wand is DefaultWand ? 5f : 0f;
        }

        internal static float EmotionPenalty(Sim sim)
        {
            float penalty = 0f;
            if (sim.BuffManager == null)
            {
                return penalty;
            }

            Motives motives = sim.Motives;
            foreach (BuffInstance instance in sim.BuffManager.Buffs)
            {
                if (instance == null || instance.mBuff == null || instance.EffectValue >= 0 ||
                    IsNeedMoodlet(instance, motives))
                {
                    continue;
                }
                penalty -= instance.EffectValue;
                if (penalty >= CastingRules.MaxEmotionPenalty)
                {
                    return CastingRules.MaxEmotionPenalty;
                }
            }
            return penalty;
        }

        private static bool IsNeedMoodlet(BuffInstance buff, Motives motives)
        {
            foreach (CommodityKind need in Needs)
            {
                if (buff.mBuff.SolveCommodity == need)
                {
                    return true;
                }
                Motive motive = motives == null ? null : motives.GetMotive(need);
                if (motive == null || motive.Tuning == null || motive.Tuning.BuffTriggers == null)
                {
                    continue;
                }
                foreach (MotiveTuning.MotiveBuffTrigger trigger in motive.Tuning.BuffTriggers)
                {
                    if (trigger.mAddBuff == buff.mBuffGuid)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        internal static void CountNeeds(Sim sim, out float penalty, out int empty, List<TooltipModifier> details)
        {
            penalty = 0f;
            empty = 0;
            Motives motives = sim.Motives;
            if (motives == null)
            {
                return;
            }

            bool thirst = motives.GetMotive(CommodityKind.VampireThirst) != null;
            foreach (CommodityKind need in Needs)
            {
                if ((thirst && need == CommodityKind.Hunger) || motives.GetMotive(need) == null)
                {
                    continue;
                }

                float min = motives.GetMin(need);
                float span = motives.GetMax(need) - min;
                if (span <= 0f)
                {
                    continue;
                }

                float aboveMinimum = motives.GetValue(need) - min;
                float amount = CastingRules.NeedPenalty(aboveMinimum / span);
                penalty += amount;
                if (aboveMinimum <= 0f)
                {
                    empty++;
                }
                if (amount > 0f && details != null)
                {
                    CasterAttributes.AddPercentModifier(details, CasterAttributes.NeedName(need), -amount);
                }
            }
        }
        internal static CastingRules ReadCapacityRules(Sim sim)
        {
            if (!IsWitch(sim)) return MagicCasters.ReadRules(sim);
            Rank rank;
            PerkRecord record = PerkProgressSource.Witch.ReadGameplay(sim.SimDescription, out rank);
            CastingRules rules = new CastingRules(rank);
            rules.Ascendancy = record != null && record.TierOf("ArcaneAscendancy") > 0;
            rules.WitchingHour = record != null && record.TierOf("TheWitchingHour") > 0;
            return rules;
        }
    }
}
