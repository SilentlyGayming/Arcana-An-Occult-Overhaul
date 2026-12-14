namespace Arcana
{
    using global::System;
    using global::System.Collections.Generic;
    using global::System.Reflection;
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Objects.Alchemy;
    using global::Sims3.Gameplay.Skills;
    using global::Sims3.Gameplay.Socializing;
    using global::Sims3.SimIFace;
    using global::Sims3.UI.Hud;

    [Flags]
    internal enum MagicSpellKind
    {
        Spell = 0,
        Curse = 1,
        Ritual = 2,
        Charm = 4
    }

    internal struct MagicSpell
    {
        internal readonly int Tier;
        internal readonly MagicSpellKind Kind;

        internal MagicSpell(int tier, MagicSpellKind kind)
        {
            Tier = tier;
            Kind = kind;
        }

        internal bool IsCurse { get { return (Kind & MagicSpellKind.Curse) != 0; } }
        internal bool IsRitual { get { return (Kind & MagicSpellKind.Ritual) != 0; } }

        internal static MagicSpell For(SpellEntry entry)
        {
            return new MagicSpell(entry.Tier, KindOf(entry.Category));
        }

        internal static MagicSpellKind KindOf(SpellCategory category)
        {
            switch (category)
            {
                case SpellCategory.Charm: return MagicSpellKind.Charm;
                case SpellCategory.Curse: return MagicSpellKind.Curse;
                case SpellCategory.Ritual: return MagicSpellKind.Ritual;
                default: return MagicSpellKind.Spell;
            }
        }
    }

    internal struct SpellAccuracy
    {
        internal const float Minimum = 0f;
        internal const float Maximum = 95f;

        internal float Starting;
        internal float RankBonus;
        internal float Overreach;
        internal float Wand;
        internal float Mood;
        internal float Needs;
        internal float DarkArts;
        internal float FinePrint;
        internal float Ascendancy;
        internal float RisingTide;
        internal float Coven;
        internal float Enchantment;
        internal float Limit;
        internal float Ceiling;
        internal float Total;
    }

    internal static class InnatePowerMath
    {
        internal static float RecoveryLimit(float capacity, bool exhausted)
        { return exhausted ? capacity * CastingRules.ExhaustionRecoveryLimit : capacity; }
        internal static float Gain(float before, float amount, float capacity, bool exhausted)
        { return Math.Max(before, Math.Min(RecoveryLimit(capacity, exhausted), before + amount)); }
        internal static float Loss(float before, float amount, float floor)
        { return Math.Max(floor, before + amount); }
    }

    internal struct PowerRecovery
    {
        internal static readonly PowerRecovery Baseline = new PowerRecovery(1f, 1f, 1f, 1f, 1f, 1f);

        internal readonly float Rank;
        internal readonly float Rest;
        internal readonly float Hour;
        internal readonly float Coven;
        internal readonly float Fizzle;
        internal readonly float Genie;

        internal PowerRecovery(float rank, float rest, float hour, float coven, float fizzle, float genie)
        {
            Rank = rank;
            Rest = rest;
            Hour = hour;
            Coven = coven;
            Fizzle = fizzle;
            Genie = genie;
        }

        internal float Rate { get { return Rank * Rest * Hour * Coven * Fizzle * Genie; } }
    }

    internal struct SpellCostFactors
    {
        internal float Apprentice, Lessons, HighWitch, Familiar, Hexweaver, OldWays, Eidetic, Innate, FinePrint, Path, Deceiver;

        internal float Multiplier
        {
            get { return Apprentice * Lessons * HighWitch * Familiar * Hexweaver * OldWays * Eidetic * Innate * FinePrint * Path * Deceiver; }
        }
    }

    internal struct CastingRules
    {
        internal const int Legendary = 5;
        internal const float PracticeExperience = 1.10f;
        internal const float FamiliarProtection = 40f;
        internal const float DarkArtsRefundChance = 25f;
        internal static float NeedPenalty(float remaining)
        {
            if (remaining <= 0.05f) return 35f;
            if (remaining <= 0.20f) return 25f;
            if (remaining <= 0.35f) return 10f;
            return 0f;
        }
        internal const float MaxEmotionPenalty = 30f;
        internal const float MagicHandsAccuracyBonus = 20f;
        internal const float LessonsDiscount = 0.25f;
        internal const float FamiliarDiscount = 0.15f;
        internal const float HexweaverDiscount = 0.25f;
        internal const float HexweaverDuration = 1.25f;
        internal const float RestPerUpgrade = 0.05f;
        internal const float WitchingHourRegen = 0.25f;
        internal const float CovenRegen = 0.20f;
        internal const float CovenFailureReduction = 0.10f;
        internal const int CovenMaximumTier = (int)Rank.Adept;
        internal const float DarkArtsPenaltyReduction = 0.50f;
        internal const float AscendancyCapacityBonus = 0.20f;
        internal const float AscendancyAccuracyBonus = 10f;
        internal const float OldWaysDiscount = 0.25f;
        internal const float OldWaysAccuracyBonus = 15f;
        internal const float OverreachPenaltyPerTier = 45f;
        internal const float UnboundCapacityBonus = 0.15f;
        internal const float AncientSorceryCost = 0.75f;
        internal const float UnboundAbilityCost = 0.10f;
        internal const float UnboundBacklashDuration = 1.25f;
        internal const float LampboundBacklashCut = 0.15f;
        internal const float LampboundAbilityDiscount = 0.10f;
        internal const float LampboundSpellCost = 0.10f;
        internal const float RisingTidePerStack = 0.05f;
        internal const int RisingTideMostStacks = 5;
        internal const float RisingTideAccuracy = 10f;
        internal const float HomeLampRegen = 0.25f;
        internal const float FinePrintAccuracy = 5f;
        internal const float FinePrintCost = 1.15f;
        internal const float DomesticDjinnDiscount = 0.25f;
        internal const float SilkenEnsorcelDiscount = 0.25f;
        internal const float SilkenEnsorcelLonger = 0.50f;
        internal const float SilkenBanishRefund = 0.50f;
        internal const float FugitiveReturn = 0.25f;
        internal const float UnleashedBacklash = 0.15f;
        internal const float UnleashedRedirectChance = 50f;
        internal const float GenieLawWishBonus = 20f;
        internal const float ExhaustionRecoveryLimit = 0.75f;
        internal const float ExhaustionRegeneration = 0.50f;
        internal const float ExhaustionDays = 7f;
        internal const float ChainsHours = 24f;
        internal const float MisfortuneHours = 24f;
        internal const float DebtShare = 0.25f;
        internal const int WishFortune = 100000;
        internal const float RedirectRange = 12f;
        internal const float RetreatRegeneration = 0.10f;
        internal const float RainRegen = 0.50f;
        internal const float RainBacklashCut = 0.25f;

        internal static float WellspringBonus(int upgrade)
        {
            return 0.10f * Math.Max(0, Math.Min(3, upgrade));
        }

        internal static float NightsBonus(int upgrade)
        {
            return 0.10f * Math.Max(0, Math.Min(3, upgrade));
        }

        internal static float EideticDiscount(int upgrade)
        {
            return upgrade <= 0 ? 0f : upgrade == 1 ? 0.07f : upgrade == 2 ? 0.15f : 0.30f;
        }

        internal static float RestBonus(int upgrade)
        {
            return RestPerUpgrade * Math.Max(0, Math.Min(3, upgrade));
        }

        internal static float ScapegoatProtection(int upgrade)
        {
            return upgrade <= 0 ? 0f : upgrade == 1 ? 25f : upgrade == 2 ? 40f : 55f;
        }

        internal float GeneralAccuracyBonus
        {
            get { return Ascendancy ? AscendancyAccuracyBonus : 0f; }
        }

        internal float SpecialtyAccuracyBonus(MagicSpell spell)
        {
            float deceiver = Fairy.Deceiver && spell.IsCurse ? FairyRules.DeceiverCurseAccuracy : 0f;
            return deceiver + (OldWays && (AllPerks || !Ascendancy) && (spell.IsCurse || spell.IsRitual || spell.Tier == Legendary)
                ? OldWaysAccuracyBonus : 0f);
        }

        internal readonly Rank Rank;
        internal readonly CasterKind Caster;
        internal bool Lessons;
        internal bool Familiar;
        internal bool Hexweaver;
        internal bool DarkArts;
        internal bool InCoven;
        internal bool Ascendancy;
        internal bool OldWays;
        internal int Eidetic;
        internal int Rest;
        internal int Nights;
        internal bool WitchingHour;
        internal int Scapegoat;
        internal bool Unbound;
        internal bool Lampbound;
        internal bool AllPerks;      // UnlockAllPerks record: exclusive perks all apply, perk features ignore rank
        internal int Wellspring;
        internal int Tide;
        internal bool AtHomeLamp;
        internal bool InLamp;
        internal bool Exhausted;
        internal bool FateSealed;
        internal bool FortuneRain;
        internal bool FinePrint;
        internal int ExtraTiers;
        internal bool RisingTide;
        internal bool DomesticDjinn;
        internal bool SilkenCommand;
        internal bool Fugitive;
        internal bool Unleashed;
        internal bool GenieLaw;
        internal bool Counterattack;
        internal bool LawOfTheLamp;
        internal FairyRules Fairy;
        internal float EnchantAccuracy, EnchantBacklash, EnchantRegeneration;
        // Occultist's Bane: Arcana-managed magic is suppressed for this caster.
        internal bool Suppressed;

        internal CastingRules(Rank rank) : this()
        {
            Rank = rank;
        }

        internal CastingRules(Rank rank, CasterKind caster) : this()
        {
            Rank = rank;
            Caster = caster;
        }

        internal CasterProfile Profile { get { return CasterProfile.For(Caster); } }
        internal bool Innate { get { return Profile.Innate; } }
        internal float BaseAccuracy { get { return Profile.BaseAccuracy; } }
        internal float InnateAccuracy { get { return Profile.InnateAccuracy; } }

        internal static Rank RankForSkill(int level)
        {
            return (Rank)Math.Max(0, Math.Min((int)Rank.HighWitch, level / 2));
        }

        internal float BaseCapacity { get { return Profile.Capacity(Rank.Novice); } }
        internal float RankCapacity { get { return Profile.Capacity(Rank); } }
        internal float Capacity { get { return RankCapacity * (Ascendancy ? 1f + AscendancyCapacityBonus : 1f) * GenieCapacity * Fairy.CapacityFactor; } }
        internal float GenieCapacity
        {
            get
            {
                return 1f + (Unbound ? UnboundCapacityBonus : 0f) + WellspringBonus(Wellspring);
            }
        }
        internal float FizzleDuration { get { return Profile.FizzleDuration(Rank) * (Unbound ? UnboundBacklashDuration : 1f); } }
        internal float AbilityCostFactor
        {
            get { return (Unbound ? 1f + UnboundAbilityCost : 1f) * (Lampbound ? 1f - LampboundAbilityDiscount : 1f); }
        }

        internal float OverreachPenalty { get { return OverreachPenaltyPerTier; } }

        internal int HighestLearnableTier
        {
            get { return Math.Min(Legendary - 1, Profile.HighestLearnableTier + ExtraTiers); }
        }
        internal bool HasBacklash { get { return Profile.Backlash; } }

        internal PowerRecovery RegenerationFactors(bool asleep, bool witchingHour, bool fizzled)
        {
            float rankBonus = Suppressed ? 0f : Profile.RankRegeneration(Rank) * (1f + Math.Max(0f, EnchantRegeneration));
            float sleepBonus = asleep ? 1f + RestBonus(Rest) + NightsBonus(Nights) : 1f;
            float hourBonus = !asleep && witchingHour && WitchingHour ? 1f + WitchingHourRegen : 1f;
            return new PowerRecovery(rankBonus, sleepBonus, hourBonus, InCoven ? 1f + CovenRegen : 1f, fizzled ? 0.80f : 1f, GenieRegeneration);
        }

        internal float GenieRegeneration
        {
            get
            {
                if (FateSealed) return 0f;
                int stacks = RisingTide ? Math.Max(0, Math.Min(RisingTideMostStacks, Tide)) : 0;
                float regeneration = 1f + stacks * RisingTidePerStack + (AtHomeLamp ? HomeLampRegen : 0f) + (FortuneRain ? RainRegen : 0f) + (InLamp ? RetreatRegeneration : 0f);
                return Exhausted ? regeneration * (1f - ExhaustionRegeneration) : regeneration;
            }
        }

        internal float FatigueDrain(float powerCost, float nativeMinimum, float nativeMaximum)
        {
            return powerCost * Math.Max(0f, nativeMaximum - nativeMinimum) / Capacity;
        }

        internal static float PowerFraction(float fatigue, float nativeMinimum, float nativeMaximum)
        {
            if (nativeMaximum <= nativeMinimum)
            {
                return 0f;
            }
            return Math.Max(0f, Math.Min(1f, (nativeMaximum - fatigue) / (nativeMaximum - nativeMinimum)));
        }

        internal float Accuracy(MagicSpell spell, float wand, float emotionPenalty, float needPenalty, int emptyNeeds)
        {
            return AccuracyFor(spell, wand, emotionPenalty, needPenalty, emptyNeeds).Total;
        }

        internal SpellAccuracy AccuracyFor(MagicSpell spell, float wand, float emotionPenalty, float needPenalty, int emptyNeeds)
        {
            SpellAccuracy result = new SpellAccuracy();
            result.Starting = BaseAccuracy;
            result.RankBonus = Profile.RankAccuracy(Rank);
            result.Wand = wand;
            result.Mood = -Math.Max(0f, Math.Min(MaxEmotionPenalty, emotionPenalty));
            result.Needs = -Math.Max(0f, needPenalty);
            result.DarkArts = DarkArts ? -DarkArtsPenaltyReduction * result.Mood : 0f;
            result.FinePrint = FinePrint ? FinePrintAccuracy : 0f;
            result.RisingTide = RisingTide && Tide > 0 ? RisingTideAccuracy : 0f;
            result.Ascendancy = GeneralAccuracyBonus;
            result.Ceiling = emptyNeeds >= 2 ? 5f : emptyNeeds == 1 ? 15f : SpellAccuracy.Maximum;
            if (Suppressed)
            {
                result.Enchantment = EnchantAccuracy;
                result.Total = SpellAccuracy.Minimum;
                return result;
            }
            if (spell.Tier == Legendary)
            {
                result.Total = float.NaN;
                return result;
            }
            int above = spell.Tier - (int)Rank;
            float tierBonus = above > 0 ? 0f : 10f * -above;
            result.Overreach = above > 0 ? -OverreachPenalty * above : 0f;
            float curseOrRitual = SpecialtyAccuracyBonus(spell);
            float raw = result.Starting + result.RankBonus + tierBonus + result.Overreach + wand;
            raw += result.Mood + result.DarkArts + result.Needs + result.FinePrint;
            result.Enchantment = EnchantAccuracy;
            raw += result.Ascendancy + curseOrRitual + result.RisingTide + result.Enchantment;
            float bounded = Math.Max(SpellAccuracy.Minimum, Math.Min(SpellAccuracy.Maximum, raw));
            float withCoven = InCoven && CovenEligible(spell) ? 100f - (100f - bounded) * (1f - CovenFailureReduction) : bounded;
            result.Coven = withCoven - bounded;
            result.Total = Math.Min(result.Ceiling, withCoven);
            result.Limit = result.Total - raw - result.Coven;
            return result;
        }

        internal static bool CovenEligible(MagicSpell spell)
        {
            return spell.Tier >= 0 && spell.Tier <= CovenMaximumTier && !spell.IsRitual;
        }

        internal SpellCostFactors CostFactors(MagicSpell spell)
        {
            bool earlyTier = spell.Tier <= (int)Rank.Apprentice;
            SpellCostFactors factors = new SpellCostFactors();
            factors.Apprentice = earlyTier ? 1f - Profile.EarlyTierDiscount(Rank) : 1f;
            factors.Lessons = earlyTier && Lessons ? 1f - LessonsDiscount : 1f;
            factors.HighWitch = 1f - Profile.RankDiscount(Rank);
            factors.Familiar = Familiar ? 1f - FamiliarDiscount : 1f;
            factors.Hexweaver = Hexweaver && spell.IsCurse ? 1f - HexweaverDiscount : 1f;
            factors.OldWays = OldWays && (AllPerks || !Ascendancy) && (spell.IsRitual || spell.Tier == Legendary) ? 1f - OldWaysDiscount : 1f;
            factors.Eidetic = spell.Tier < (int)Rank && Eidetic > 0 ? 1f - EideticDiscount(Eidetic) : 1f;
            factors.Innate = Unbound ? AncientSorceryCost : Profile.InnateSpellCost;
            factors.FinePrint = FinePrint ? FinePrintCost : 1f;
            factors.Path = Lampbound ? 1f + LampboundSpellCost : 1f;
            factors.Deceiver = Fairy.Deceiver && spell.IsCurse ? 1f - FairyRules.DeceiverCurseDiscount : 1f;
            return factors;
        }

        internal float CostMultiplier(MagicSpell spell)
        {
            return CostFactors(spell).Multiplier;
        }

        internal float FinalCost(float baseCost, MagicSpell spell, float drainMultiplier)
        {
            return baseCost * CostMultiplier(spell) * drainMultiplier;
        }

        internal float NativeCorrection(float baseCost, MagicSpell spell, float nativeDrain, float drainMultiplier,
            float nativeMinimum, float nativeMaximum)
        {
            return FatigueDrain(FinalCost(baseCost, spell, drainMultiplier), nativeMinimum, nativeMaximum) - nativeDrain * drainMultiplier;
        }

        internal void CostRange(MagicSpellKind kind, out float minimum, out float maximum)
        {
            minimum = maximum = CostMultiplier(new MagicSpell(0, kind));
            for (int tier = 1; tier <= HighestTier; tier++)
            {
                float cost = CostMultiplier(new MagicSpell(tier, kind));
                minimum = Math.Min(minimum, cost);
                maximum = Math.Max(maximum, cost);
            }
        }

        internal int FirstOverreachTier
        {
            get
            {
                int tier = (int)Rank + 1;
                return tier <= HighestLearnableTier ? tier : -1;
            }
        }

        internal int HighestTier
        {
            get { return Math.Min((int)Rank, HighestLearnableTier); }
        }

        internal float ReboundChance(MagicSpell spell)
        {
            return spell.Tier == Legendary ? 0f : Profile.ReboundChance(spell.Tier);
        }

        internal float BacklashCut
        {
            get { return Lampbound ? LampboundBacklashCut : 0f; }
        }

        internal float BacklashChance(MagicSpell spell, float accuracy)
        {
            if (!HasBacklash || float.IsNaN(accuracy)) return 0f;
            float success = Math.Max(0f, Math.Min(100f, accuracy));
            float chance = NaturalBacklash(spell, success) * (1f - BacklashCut) * (FortuneRain ? 1f - RainBacklashCut : 1f) * (Unleashed ? 1f + UnleashedBacklash : 1f);
            return Math.Min(100f, Math.Max(Profile.BacklashFloor(spell.Tier), chance * Math.Max(0f, 1f + EnchantBacklash)));
        }

        internal float NaturalBacklash(MagicSpell spell, float success)
        {
            return 100f - success + success * ReboundChance(spell) / 100f;
        }

        internal float RefundFraction(MagicSpell spell)
        {
            return spell.IsCurse ? 0.85f : 0.70f;
        }

        internal float ScapegoatChance
        {
            get { return ScapegoatProtection(Scapegoat); }
        }
    }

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
            return ReadRules(sim, null);
        }

        internal static CastingRules ReadRules(Sim sim, PerkRecord fairyPerks)
        {
            CasterKind kind;
            if (!TryKind(sim, out kind)) return new CastingRules(Rank.Novice);
            if (kind == CasterKind.Witch) return CastingContext.ReadRules(sim);
            CastingRules rules = new CastingRules(CastingRules.RankForSkill(SkillLevel(sim, kind)), kind);
            if (kind == CasterKind.Genie) return EnchantmentEffects.ModifyRules(sim, GeniePerks.Apply(sim, rules));
            return EnchantmentEffects.ModifyRules(sim, fairyPerks == null ? FairyPower.Apply(sim, rules) : FairyPower.Apply(sim, rules, fairyPerks));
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

        // The caster's own reserve, without a Better Together partner.
        internal static float PersonalPower(Sim sim, CastingRules rules)
        {
            return rules.Caster == CasterKind.Genie && WishAging.IsSponsor(sim) ? 0f : RealPower(sim, rules);
        }

        // Power available for ordinary costs: the caster's own reserve plus a Better Together partner's.
        internal static float AvailablePower(Sim sim, CastingRules rules)
        {
            float own = PersonalPower(sim, rules);
            if (rules.Suppressed || (rules.Caster == CasterKind.Genie && WishAging.IsSponsor(sim))) return own;
            float partner = SharedPower.PartnerPower(sim);
            return partner > 0f ? Math.Max(0f, own) + partner : own;
        }

        // Linked ordinary costs are shared; a failed shared payment never charges just one Sim.
        internal static float SpendInnate(Sim sim, CastingRules rules, float cost)
        {
            if (rules.Caster == CasterKind.Genie && WishAging.IsSponsor(sim)) return 0f;
            float wanted = Math.Max(0f, cost);
            float own = Math.Max(0f, RealPower(sim, rules));
            SharedPower.TracePayment(sim, "innate", wanted, own);
            if (rules.Suppressed) return 0f;
            if (SharedPower.Partner(sim) == null) return SpendPersonal(sim, rules, wanted);
            float spent;
            if (!SharedPower.Spend(sim, rules, wanted, out spent)) return 0f;
            if (rules.Caster == CasterKind.Genie && spent > 0f) GeniePerks.Return(sim, rules, spent);
            return wanted;
        }

        private static float SpendPersonal(Sim sim, CastingRules rules, float cost)
        {
            float spent = Math.Min(Math.Max(0f, cost), Math.Max(0f, RealPower(sim, rules)));
            if (spent <= 0f) return 0f;
            if (rules.Caster == CasterKind.Fairy)
            {
                return FairyPower.Spend(sim, rules, spent);
            }
            else if (rules.Caster == CasterKind.Genie)
            {
                spent = -GeniePower.Change(sim.SimDescription, -spent);
                if (spent > 0f) GeniePerks.Return(sim, rules, spent);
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
                if (GeneratedHands == null) GeneratedHands = WorldStateOwnership.Own("hands", new List<MagicHands>());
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

        internal static void ReconcileWorld(bool transitioning)
        {
            WorldStateOwnership.Reconcile("hands", ref GeneratedHands, transitioning);
            if (GeneratedHands != null) GeneratedHands.RemoveAll(delegate(MagicHands item)
            {
                if (item == null || item.HasBeenDestroyed) return true;
                GameObject registered = global::Sims3.Gameplay.GlobalFunctions.ConvertGuidToObject<GameObject>(item.ObjectId);

                return registered != null && !object.ReferenceEquals(registered, item);
            });
        }

        internal static void UpdateAllHands(Sim[] sims)
        {
            foreach (Sim sim in sims)
                if (NeedsHands(sim)) EnsureHands(sim);
            if (GeneratedHands == null || GeneratedHands.Count == 0) return;
            GeneratedHands.RemoveAll(delegate(MagicHands item) { return item == null || item.HasBeenDestroyed; });
            Dictionary<Sim, bool> owners = new Dictionary<Sim, bool>();
            bool unresolved = false;
            foreach (MagicHands hands in GeneratedHands)
            {
                if (!hands.InInventory) continue;
                global::Sims3.Gameplay.Inventory parent = hands.ItemComp == null ? null : hands.ItemComp.InventoryParent;
                Sim owner = parent == null ? null : parent.Owner as Sim;
                if (owner == null || owner.HasBeenDestroyed || owner.Inventory == null || !owner.Inventory.Contains(hands))
                {
                    unresolved = true;
                    continue;
                }
                if (!NeedsHands(owner)) owners[owner] = true;
            }
            if (unresolved)
            {
                foreach (Sim sim in sims)
                    if (sim != null && !sim.HasBeenDestroyed && !NeedsHands(sim)) owners[sim] = true;
            }
            foreach (Sim owner in owners.Keys) UpdateHands(owner);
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
            PerkRecord record = WitchProgressStore.Ledger.ReadCommitted(sim.SimDescription);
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
