namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;

    // Absolute, signed Fairy Magical Power saved with the Sim. The native aura motive is kept full so it never limits or charges anything.
    internal static class FairyPower
    {
        internal const float RegenerationPerHour = 10f;
        internal const float StarvationDeath = -100f;
        internal const string AbsorbBonusKey = "absorb.bonus";
        internal const string AbsorbEndsKey = "absorb.ends";
        internal const string WorldUndoneKey = "worldundone.ends";
        internal const string LifespanKey = "worldundone.days";

        internal static bool IsFairy(Sim sim)
        {
            CasterKind kind;
            return MagicCasters.TryKind(sim, out kind) && kind == CasterKind.Fairy;
        }

        internal static SpellKnowledgeSkill Read(SimDescription sim, bool create)
        {
            return SpellKnowledge.Read(sim, create);
        }

        // Older saves held a fraction of the fixed 100-point pool; migrating from that basis never grants free power.
        internal static float Get(Sim sim, CastingRules rules)
        {
            if (sim == null || sim.SimDescription == null) return 0f;
            SpellKnowledgeSkill state = Read(sim.SimDescription, true);
            if (state == null) return NativeFraction(sim) * Math.Min(rules.Capacity, FairyProfile.LegacyCapacity);
            if (float.IsNaN(state.FairyPower)) state.FairyPower = Math.Min(rules.Capacity, NativeFraction(sim) * FairyProfile.LegacyCapacity);
            if (state.FairyPower > rules.Capacity) state.FairyPower = rules.Capacity;
            return state.FairyPower;
        }

        internal static bool IsExhausted(SimDescription sim)
        {
            SpellKnowledgeSkill state = Read(sim, false);
            return state != null && state.FairyExhaustEnds > SimClock.CurrentTicks;
        }

        internal static float RecoveryLimit(float capacity, bool exhausted)
        {
            return exhausted ? capacity * CastingRules.ExhaustionRecoveryLimit : capacity;
        }

        // Gains never lower power already held above the exhaustion ceiling; losses stop at zero unless starvation may continue.
        internal static float Change(Sim sim, CastingRules rules, float amount, bool signedDrain)
        {
            if (sim == null || amount == 0f || float.IsNaN(amount) || float.IsInfinity(amount)) return 0f;
            SpellKnowledgeSkill state = Read(sim.SimDescription, true);
            if (state == null) return 0f;
            float before = Get(sim, rules);
            float after;
            if (amount > 0f) after = Math.Max(before, Math.Min(RecoveryLimit(rules.Capacity, rules.Fairy.Exhausted), before + amount));
            else
            {
                float floor = signedDrain && CanStarve(sim, rules) ? StarvationDeath : Math.Min(before, 0f);
                after = Math.Max(floor, before + amount);
            }
            if (after == before) return 0f;
            state.FairyPower = after;
            JournalBootstrap.RefreshMeter();
            return after - before;
        }

        internal static float Spend(Sim sim, CastingRules rules, float cost)
        {
            float available = Math.Max(0f, Get(sim, rules));
            float spent = Math.Min(Math.Max(0f, cost), available);
            if (spent > 0f) Change(sim, rules, -spent, false);
            PinNative(sim);
            return spent;
        }

        internal static bool CanStarve(Sim sim, CastingRules rules)
        {
            return rules.Fairy.Feeling && sim != null && sim.SimDescription != null && (sim.IsSelectable || sim.SimDescription.Household == Household.ActiveHousehold);
        }

        internal static void PinNative(Sim sim)
        {
            if (sim == null || sim.Motives == null || sim.Motives.GetMotive(CommodityKind.AuraPower) == null) return;
            float missing = sim.Motives.GetMax(CommodityKind.AuraPower) - sim.Motives.GetValue(CommodityKind.AuraPower);
            if (missing > 0f) sim.Motives.ChangeValue(CommodityKind.AuraPower, missing);
        }

        private static float NativeFraction(Sim sim)
        {
            if (sim.Motives == null || sim.Motives.GetMotive(CommodityKind.AuraPower) == null) return 1f;
            float minimum = sim.Motives.GetMin(CommodityKind.AuraPower);
            float span = sim.Motives.GetMax(CommodityKind.AuraPower) - minimum;
            return span <= 0f ? 1f : Math.Max(0f, Math.Min(1f, (sim.Motives.GetValue(CommodityKind.AuraPower) - minimum) / span));
        }

        // Mood without Arcana's own depletion moodlets, so starvation cannot feed itself.
        internal static float EffectiveMood(Sim sim)
        {
            if (sim == null || sim.MoodManager == null) return 0f;
            float mood = sim.MoodManager.MoodValue;
            if (sim.BuffManager != null)
                foreach (BuffNames depletion in FairyMoodlets.Depletion)
                {
                    BuffInstance instance = sim.BuffManager.GetElement(depletion);
                    if (instance != null) mood -= instance.EffectValue;
                }
            return mood;
        }

        internal static CastingRules Apply(Sim sim, CastingRules rules)
        {
            if (sim == null || sim.SimDescription == null) return rules;
            PerkRecord perks=FairyProgressStore.Ledger.ReadCommitted(sim.SimDescription.SimDescriptionId);
            rules.AllPerks=perks!=null && perks.Unrestricted;
            FairyRules fairy = FairyPerkLayer.Read(perks);
            SpellKnowledgeSkill state = Read(sim.SimDescription, false);
            long now = SimClock.CurrentTicks;
            fairy.Exhausted = state != null && state.FairyExhaustEnds > now;
            fairy.WorldUndone = fairy.DreadWolf && state != null && state.Timer(WorldUndoneKey) > now;
            if (fairy.Feeling) fairy.Emotion = FairyRules.EmotionFor(EffectiveMood(sim));
            rules.Fairy = fairy;
            if (fairy.Deceiver) rules.ExtraTiers += 1;
            return rules;
        }

        internal static float RegenerationBonus(Sim sim, CastingRules rules)
        {
            SpellKnowledgeSkill state = Read(sim.SimDescription, false);
            long now = SimClock.CurrentTicks;
            float absorb = state != null && state.Timer(AbsorbEndsKey) > now ? state.Value(AbsorbBonusKey) : 0f;
            int bonds = state == null ? 0 : state.FairyBonds.Count;
            return rules.Fairy.RegenerationBonus(FairyContext.InFairyHouse(sim), sim.IsOutside, EnchantedGrove.IsResting(sim), absorb, bonds, rules.Rank)
                + rules.EnchantRegeneration;
        }

        internal static float HourlyRate(Sim sim, CastingRules rules)
        {
            bool fizzled = sim.BuffManager != null && sim.BuffManager.HasElement(MagicRecovery.FizzleBuff);
            float rate = rules.Fairy.SignedRate(RegenerationBonus(sim, rules));
            if (rate > 0f && fizzled) rate *= 0.80f;
            return rate * RegenerationPerHour;
        }

        internal static void RegenerateAll(float minutes, Sim[] sims)
        {
            long now = SimClock.CurrentTicks;
            foreach (Sim sim in sims)
            {
                if (!IsFairy(sim) || sim.HasBeenDestroyed || sim.SimDescription == null || sim.SimDescription.IsDead) continue;
                try
                {
                    PinNative(sim);
                    CastingRules rules = MagicCasters.ReadRules(sim);
                    SpellKnowledgeSkill state = Read(sim.SimDescription, true);
                    if (state == null) continue;
                    state.PruneTimers(now);
                    if (state.Timer(AbsorbEndsKey) == 0) state.SetValue(AbsorbBonusKey, 0f);
                    FairyNeeds.Refresh(sim);
                    float power = Get(sim, rules);
                    float change = HourlyRate(sim, rules) * minutes / 60f;
                    if (change > 0f && power < RecoveryLimit(rules.Capacity, rules.Fairy.Exhausted)) Change(sim, rules, change, false);
                    else if (change < 0f) Change(sim, rules, change, true);
                    FairyAuras.Upkeep(sim, rules);
                    FairyMischief.SlowAging(sim, rules, minutes);
                    LastingFeelings.MaintainBonds(sim);
                    FairyMoodlets.UpdateDepletion(sim, rules, Get(sim, rules));
                }
                catch (ResetException)
                {
                    throw;
                }
                catch (Exception error)
                {
                    JournalBootstrap.ReportOnce("Fairy power upkeep", error);
                }
            }
        }

        internal static void StartExhaustion(Sim sim)
        {
            SpellKnowledgeSkill state = Read(sim.SimDescription, true);
            if (state == null) return;
            state.FairyExhaustEnds = SimClock.CurrentTicks + SimClock.ConvertToTicks(CastingRules.ExhaustionDays * 24f, TimeUnit.Hours);
            FairyMoodlets.Give(sim, FairyMoodlets.Exhaustion, CastingRules.ExhaustionDays * 24f * 60f);
        }
    }

    internal static class FairyContext
    {
        // Native Fairy House activities are matched by their runtime type names; the Enchanted Grove never counts.
        internal static bool InFairyHouse(Sim sim)
        {
            InteractionInstance current = sim == null ? null : sim.CurrentInteraction;
            if (current == null || current is EnchantedGrove) return false;
            string type = current.GetType().FullName ?? String.Empty;
            string definition = current.InteractionDefinition == null ? String.Empty : current.InteractionDefinition.GetType().FullName ?? String.Empty;
            return type.IndexOf("FairyHouse", StringComparison.OrdinalIgnoreCase) >= 0
                || definition.IndexOf("FairyHouse", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    internal static class FairyPerkLayer
    {
        internal static FairyRules Read(PerkRecord record)
        {
            FairyRules rules = new FairyRules();
            rules.Active = true;
            if (record == null) return rules;
            rules.Essence = Math.Min(3, record.TierOf("FaerieEssence"));
            rules.SweetDreams = Math.Min(3, record.TierOf("SweetDreams"));
            rules.FairTrade = Math.Min(3, record.TierOf("GiftOfTheFae"));
            rules.SweetTooth = Owns(record, "EmotionalAppetite");
            rules.Resonance = Owns(record, "Resonance");
            rules.Feeling = Owns(record, "FairyGraces");
            rules.Catching = Owns(record, "KindredSpirits");
            rules.Court = Owns(record, "HeartOfTheCourt");
            rules.OddJobs = Owns(record, "Spellbinding");
            rules.DustBunnies = Owns(record, "FairyDust");
            rules.TwiceCharmed = Owns(record, "MasterCraftsman");
            rules.Relics = Owns(record, "GreaterEnchantment");
            rules.MadeToLast = Owns(record, "LivingMagic");
            rules.Heirlooms = Owns(record, "Masterwork");
            rules.FairyRing = Owns(record, "NurtureNature");
            rules.MagicBeans = Owns(record, "ForagerFae");
            rules.DewDrop = Owns(record, "ChildOfTheEarth");
            rules.GoodFolk = Owns(record, "WildGrowth");
            rules.Birds = Owns(record, "AncientGrove");
            rules.Changeling = Owns(record, "MotherNaturesGift");
            rules.Trickster = Owns(record, "TheTrickster");
            rules.Mistaken = Owns(record, "SilverTongue");
            rules.FortunesFool = Owns(record, "FortunesFool");
            rules.LastLaugh = Owns(record, "TheLastLaugh");
            rules.Deceiver = Owns(record, "TheGreatDeceiver");
            rules.DreadWolf = Owns(record, "TheDreadWolf");
            return rules;
        }

        private static bool Owns(PerkRecord record, string key)
        {
            return record.TierOf(key) > 0;
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::System;

    // Committed Fairy perks and live Fairy states. Pending purchases never reach this struct.
    internal struct FairyRules
    {
        internal const float EssencePerLevel = 0.10f;
        internal const float CourtCapacity = 0.25f;
        internal const float DreadWolfCapacity = 0.25f;
        internal const float WorldUndoneCapacity = 0.50f;
        internal const float WorldUndoneRegeneration = 1.00f;
        internal const float TricksterDiscount = 0.25f;
        internal const float RelicDiscount = 0.35f;
        internal const float DeceiverCurseDiscount = 0.25f;
        internal const float DeceiverCurseAccuracy = 15f;
        internal const float DewDropRegeneration = 0.25f;
        internal const float SweetDreamsPerLevel = 0.10f;
        internal const float FeelingHouseRegeneration = 0.20f;
        internal const float BondRegeneration = 0.10f;
        internal const int MostBonds = 3;
        internal const float StarvationDrainCut = 0.25f;
        internal const float LastLaughRefund = 0.05f;
        internal const float RefundHourlyCap = 25f;
        internal const float GroveRegeneration = 0.10f;

        internal bool Active;
        internal int Essence;
        internal int SweetDreams;
        internal int FairTrade;
        internal bool SweetTooth;
        internal bool Resonance;
        internal bool Feeling;
        internal bool Catching;
        internal bool Court;
        internal bool OddJobs;
        internal bool DustBunnies;
        internal bool TwiceCharmed;
        internal bool Relics;
        internal bool MadeToLast;
        internal bool Heirlooms;
        internal bool FairyRing;
        internal bool MagicBeans;
        internal bool DewDrop;
        internal bool GoodFolk;
        internal bool Birds;
        internal bool Changeling;
        internal bool Trickster;
        internal bool Mistaken;
        internal bool FortunesFool;
        internal bool LastLaugh;
        internal bool Deceiver;
        internal bool DreadWolf;
        internal int Emotion;
        internal bool WorldUndone;
        internal bool Exhausted;

        internal static float FairTradeDiscount(int level)
        {
            return level <= 0 ? 0f : level == 1 ? 0.10f : level == 2 ? 0.15f : 0.20f;
        }

        internal static float EmotionCapacity(int emotion)
        {
            switch (emotion)
            {
                case 2: return 1.25f;
                case 1: return 1.10f;
                case -1: return 0.90f;
                case -2: return 0.75f;
                default: return 1f;
            }
        }

        // Signed share of the base rate for each emotional state; negative states drain.
        internal static float EmotionRate(int emotion)
        {
            switch (emotion)
            {
                case 2: return 1.20f;
                case 1: return 1.10f;
                case -1: return -0.25f;
                case -2: return -0.50f;
                default: return 1f;
            }
        }

        internal static int EmotionFor(float mood)
        {
            if (mood >= 75f) return 2;
            if (mood >= 25f) return 1;
            if (mood <= -75f) return -2;
            if (mood <= -25f) return -1;
            return 0;
        }

        internal float CapacityFactor
        {
            get
            {
                float factor = 1f + EssencePerLevel * Math.Max(0, Math.Min(3, Essence));
                if (Court) factor *= 1f + CourtCapacity;
                if (DreadWolf) factor *= 1f + DreadWolfCapacity;
                if (WorldUndone) factor *= 1f + WorldUndoneCapacity;
                if (Feeling) factor *= EmotionCapacity(Emotion);
                return factor;
            }
        }

        internal int AuraLimit { get { return Court ? 3 : Catching ? 2 : 1; } }
        internal float AbilityMultiplier(CostTags tags)
        {
            float factor = 1f;
            if ((tags & CostTags.Enchantment) != 0)
            {
                if (Relics && (tags & CostTags.Relic) != 0) factor *= 1f - RelicDiscount;
                return factor;
            }
            factor *= 1f - FairTradeDiscount(FairTrade);
            bool mischief = (tags & (CostTags.Trick | CostTags.Trap)) != 0;
            if (mischief && Trickster) factor *= 1f - TricksterDiscount;
            if (mischief && DreadWolf) factor = 0f;
            return factor;
        }

        // A single pinch of dust is offered when any owned perk covers this kind of cost.
        internal bool DustEligible(CostTags tags)
        {
            if ((tags & CostTags.Enchantment) != 0) return DustBunnies;
            if (DewDrop || FortunesFool) return true;
            return Resonance && (tags & CostTags.Emotion) != 0;
        }

        internal float RegenerationBonus(bool inFairyHouse, bool outdoors, bool inGrove, float absorbBonus, int bonds, Rank rank)
        {
            float bonus = CasterProfile.Fairy.RankRegeneration(rank) - 1f;
            if (inFairyHouse)
            {
                bonus += SweetDreamsPerLevel * Math.Max(0, Math.Min(3, SweetDreams));
                if (SweetDreams >= 3 && Feeling) bonus += FeelingHouseRegeneration;
            }
            if (outdoors && DewDrop) bonus += DewDropRegeneration;
            if (inGrove) bonus += GroveRegeneration;
            bonus += Math.Max(0f, absorbBonus);
            bonus += BondRegeneration * Math.Max(0, Math.Min(MostBonds, bonds));
            if (WorldUndone) bonus += WorldUndoneRegeneration;
            return bonus;
        }

        // Positive states scale recovery up; negative states drain, softened but never reversed by bonuses.
        internal float SignedRate(float bonus)
        {
            float share = Feeling ? EmotionRate(Emotion) : 1f;
            if (share >= 0f)
            {
                float rate = share * (1f + Math.Max(0f, bonus));
                return Exhausted ? rate * (1f - CastingRules.ExhaustionRegeneration) : rate;
            }
            float drain = share / (1f + Math.Max(0f, bonus));
            return Essence >= 3 ? drain * (1f - StarvationDrainCut) : drain;
        }
    }
}
