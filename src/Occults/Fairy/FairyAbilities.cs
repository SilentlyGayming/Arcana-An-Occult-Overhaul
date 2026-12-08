namespace SupernaturalExpanded.Journal
{
    using System;
    using System.Collections.Generic;

    internal sealed class FairyAbility
    {
        internal readonly string Id, PerkKey;
        internal readonly Rank Rank;
        internal readonly float BaseCost;
        internal readonly bool Custom;
        internal ChargeKind Charge;
        internal CostTags Tags;
        internal RecurringCost Upkeep;
        internal float CooldownHours;
        internal string[] NativeTokens = new string[0];

        internal FairyAbility(string id, Rank rank, string perkKey, float baseCost, bool custom)
        {
            Id = id; Rank = rank; PerkKey = perkKey; BaseCost = baseCost; Custom = custom;
            Charge = baseCost < 0f ? ChargeKind.FullReserve : baseCost == 0f ? ChargeKind.Free : ChargeKind.Upfront;
            Tags = CostTags.Ability;
        }

        internal FairyAbility Fixed() { Charge = ChargeKind.Fixed; return this; }
        internal FairyAbility Tag(CostTags tags) { Tags |= tags; return this; }
        internal FairyAbility Sustained(float amount, float minutes) { Upkeep = new RecurringCost(amount, minutes); return this; }
        internal FairyAbility Cooldown(float hours) { CooldownHours = hours; return this; }
        internal FairyAbility Native(params string[] tokens) { NativeTokens = tokens; return this; }
        // The same ability at another base cost, for powers priced per choice (Manifest Seed rarity).
        internal FairyAbility WithCost(float baseCost)
        {
            FairyAbility priced = new FairyAbility(Id, Rank, PerkKey, baseCost, Custom);
            priced.Charge = baseCost < 0f || Charge == ChargeKind.Fixed ? Charge : priced.Charge;
            priced.Tags = Tags; priced.Upkeep = Upkeep; priced.CooldownHours = CooldownHours; priced.NativeTokens = NativeTokens;
            return priced;
        }

    }

    internal static class FairyAbilityCatalog
    {
        // Mod ranks and stable committed perk keys, not vanilla Fairy Magic skill thresholds.
        // -1 means the whole current maximum; Fixed costs ignore every discount. Native tokens match runtime type names and social keys.
        internal static readonly FairyAbility[] All = {
            new FairyAbility("flight_of_felicity", Rank.Novice, "", 10f, false).Native("flightoffelicity"),
            new FairyAbility("aura_soothing", Rank.Apprentice, "Heartstrings", 10f, false).Tag(CostTags.Aura | CostTags.Emotion).Sustained(1f, 10f).Native("aura+sooth", "aura+calm"),
            new FairyAbility("aura_creativity", Rank.Apprentice, "Heartstrings", 10f, false).Tag(CostTags.Aura | CostTags.Emotion).Sustained(1f, 10f).Native("aura+creativ"),
            new FairyAbility("aura_body_mind", Rank.Apprentice, "Heartstrings", 15f, false).Tag(CostTags.Aura | CostTags.Emotion).Sustained(1.5f, 10f).Native("aura+body", "aura+mind"),
            new FairyAbility("project_emotion", Rank.Apprentice, "Heartstrings", 15f, true).Tag(CostTags.Emotion | CostTags.Custom),
            new FairyAbility("fairy_repair", Rank.Apprentice, "Spellbinding", 15f, false).Native("fairy+repair", "fairy+fix"),
            new FairyAbility("bloom", Rank.Apprentice, "NurtureNature", 15f, false).Native("bloom"),
            new FairyAbility("hot_head", Rank.Apprentice, "TheTrickster", 10f, false).Tag(CostTags.Trick).Native("hothead"),
            new FairyAbility("chattering_teeth", Rank.Apprentice, "TheTrickster", 10f, false).Tag(CostTags.Trick).Native("chatteringteeth"),
            new FairyAbility("toilet_trap", Rank.Apprentice, "TheTrickster", 10f, false).Tag(CostTags.Trap).Native("trap+toilet"),
            new FairyAbility("shower_trap", Rank.Apprentice, "TheTrickster", 10f, false).Tag(CostTags.Trap).Native("trap+shower"),
            new FairyAbility("create_fairy_dust", Rank.Adept, "", 10f, true).Fixed().Tag(CostTags.Custom).Cooldown(12f),
            new FairyAbility("absorb_emotion", Rank.Adept, "EmotionalAppetite", 0f, true).Tag(CostTags.Emotion | CostTags.Custom),
            new FairyAbility("bottle_emotion", Rank.Adept, "Resonance", 25f, true).Fixed().Tag(CostTags.Emotion | CostTags.Custom),
            new FairyAbility("manifest_seed", Rank.Adept, "ForagerFae", 15f, true).Tag(CostTags.Custom),
            new FairyAbility("tummy_twister", Rank.Adept, "TheTrickster", 20f, false).Tag(CostTags.Trick).Native("tummytwister"),
            new FairyAbility("trash_can_trap", Rank.Adept, "TheTrickster", 15f, false).Tag(CostTags.Trap).Native("trap+trash"),
            new FairyAbility("false_face", Rank.Adept, "SilverTongue", 25f, true).Tag(CostTags.Custom),
            new FairyAbility("disappearing_act", Rank.Adept, "SilverTongue", 20f, true).Tag(CostTags.Custom),
            new FairyAbility("twist_fortune", Rank.Adept, "FortunesFool", 25f, true).Tag(CostTags.Custom),
            new FairyAbility("influence_relationship", Rank.Master, "FairyGraces", 30f, true).Tag(CostTags.Emotion | CostTags.Custom),
            new FairyAbility("elfshot", Rank.Master, "WildGrowth", 35f, true).Tag(CostTags.Custom),
            new FairyAbility("fairy_healing", Rank.Master, "WildGrowth", 35f, true).Tag(CostTags.Custom),
            new FairyAbility("enchanted_grove", Rank.Master, "WildGrowth", 0f, true).Tag(CostTags.Custom),
            new FairyAbility("skivvies", Rank.Master, "TheLastLaugh", 25f, false).Tag(CostTags.Trick).Native("skivvies"),
            new FairyAbility("gold_and_toads", Rank.Master, "TheLastLaugh", 30f, false).Tag(CostTags.Trick).Native("goldandtoads"),
            new FairyAbility("sofa_trap", Rank.Master, "TheLastLaugh", 20f, false).Tag(CostTags.Trap).Native("trap+sofa", "trap+couch", "trap+seat"),
            new FairyAbility("lasting_feelings", Rank.HighWitch, "HeartOfTheCourt", 50f, true).Tag(CostTags.Emotion | CostTags.Custom).Cooldown(24f),
            new FairyAbility("animal_communion", Rank.HighWitch, "AncientGrove", 40f, true).Tag(CostTags.Custom),
            new FairyAbility("bestow_fairy_essence", Rank.HighWitch, "MotherNaturesGift", -1f, true).Tag(CostTags.Custom).Cooldown(168f),
            new FairyAbility("inner_beauty", Rank.HighWitch, "TheLastLaugh", 40f, false).Tag(CostTags.Trick).Native("innerbeauty"),
            new FairyAbility("mailbox_trap", Rank.HighWitch, "TheLastLaugh", 25f, false).Tag(CostTags.Trap).Native("trap+mailbox"),
            new FairyAbility("llama_trap", Rank.HighWitch, "TheLastLaugh", 30f, false).Tag(CostTags.Trap).Native("trap+llama"),
            new FairyAbility("mixed_blessings", Rank.HighWitch, "TheGreatDeceiver", 50f, true).Tag(CostTags.Custom),
            new FairyAbility("shattering_veil", Rank.HighWitch, "TheDreadWolf", -1f, true).Tag(CostTags.Custom).Cooldown(168f),
        };

        internal static FairyAbility Find(string id)
        {
            foreach (FairyAbility ability in All) if (ability.Id == id) return ability;
            return null;
        }

        internal static bool Unlocked(FairyAbility ability, Rank rank, PerkRecord perks)
        {
            if (ability == null) return false;
            if(perks!=null && perks.Unrestricted)return true;
            bool perkGranted = !String.IsNullOrEmpty(ability.PerkKey);
            if (perkGranted && (perks == null || perks.TierOf(ability.PerkKey) == 0)) return false;
            // Ordinary Sims retain the configured perk and rank gates.
            return rank >= ability.Rank;
        }

        internal static List<GrimoireEntry> Entries(SimIdentity identity)
        {
            List<GrimoireEntry> result = new List<GrimoireEntry>();
            if (identity == null || identity.Description == null) return result;
            Rank rank;
            if (!FairyRankReader.TryRead(identity.Description, out rank)) rank = Rank.Novice;
            PerkRecord perks = FairyProgressStore.Ledger.ReadCommitted(identity.SimDescriptionId);
            foreach (FairyAbility ability in All)
            {
                if (!Unlocked(ability, rank, perks)) continue;
                string prefix = "Arcana.Fairy.Ability." + ability.Id;
                string description = AbilityDetails.Description(prefix);
                CostQuote quote = FairyCosts.Quote(identity.Description, ability, false);
                GrimoireEntry entry = new GrimoireEntry("fairy_" + ability.Id, JournalText.Get(ability.Id == EnchantedGrove.PowerId
                    ? "Arcana.Fairy.EnchantedGrove.Name" : prefix + ".Name"),
                    OverviewProviders.GetRomanNumeral((int)ability.Rank + 1), (int)ability.Rank, quote.Upfront, description);
                entry.CostCaption = FairyCosts.Caption(quote);
                entry.Requirement = FairyCosts.Explain(description, quote);
                AbilityDetails.Finish(entry, ability.Id == "project_emotion" && perks != null && perks.TierOf("KindredSpirits") > 0
                    ? AbilityDetails.Hours(ProjectEmotion.RoomHours) : AbilityDetails.FairyDuration(ability.Id));
                entry.Requirement = FairyCosts.Explain(entry.Requirement, quote);
                result.Add(entry);
            }
            return result;
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using System;
    using System.Collections.Generic;
    using System.Text;
    using Sims3.Gameplay.Abstracts;
    using Sims3.Gameplay.ActorSystems;
    using Sims3.Gameplay.Actors;
    using Sims3.Gameplay.Autonomy;
    using Sims3.Gameplay.CAS;
    using Sims3.Gameplay.Interactions;
    using Sims3.Gameplay.Interfaces;
    using Sims3.Gameplay.Objects.Fishing;
    using Sims3.Gameplay.Objects.FoodObjects;
    using Sims3.Gameplay.Objects.Insect;
    using Sims3.Gameplay.Objects.Miscellaneous;
    using Sims3.Gameplay.Objects.Spawners;
    using Sims3.Gameplay.Utilities;
    using Sims3.SimIFace;

    // The single Fairy pricing path for the Grimoire, menu tests, execution and refunds.
    internal static class FairyCosts
    {
        internal static CastingRules RulesFor(SimDescription sim)
        {
            Sim live = sim == null ? null : sim.CreatedSim;
            if (live != null && FairyPower.IsFairy(live)) return MagicCasters.ReadRules(live);
            Rank rank;
            if (!FairyRankReader.TryRead(sim, out rank)) rank = Rank.Novice;
            CastingRules rules = new CastingRules(rank, CasterKind.Fairy);
            rules.Fairy = FairyPerkLayer.Read(sim == null ? null : FairyProgressStore.Ledger.ReadCommitted(sim.SimDescriptionId));
            return rules;
        }

        internal static CostQuote Quote(CastingRules rules, FairyAbility ability, bool useDust)
        {
            float multiplier = rules.Fairy.AbilityMultiplier(ability.Tags);
            bool dust = ability.Charge == ChargeKind.Upfront && multiplier > 0f && rules.Fairy.DustEligible(ability.Tags);
            return MagicCostRules.Quote(ability.Charge, ability.BaseCost, ability.Upkeep, rules.Capacity, multiplier, dust, useDust);
        }

        internal static CostQuote Quote(SimDescription sim, FairyAbility ability, bool useDust)
        {
            return Quote(RulesFor(sim), ability, useDust);
        }

        // Dust is applied automatically whenever the cost qualifies and a pinch is carried.
        internal static CostQuote Execution(Sim actor, CastingRules rules, FairyAbility ability)
        {
            CostQuote plain = Quote(rules, ability, false);
            if (!plain.DustEligible || !FairyDustSupply.HasAny(actor)) return plain;
            return Quote(rules, ability, true);
        }

        internal static string Caption(CostQuote quote)
        {
            string upfront = MagicCostRules.Number(quote.Upfront);
            if (!quote.Recurring.Active) return upfront;
            return JournalText.Format("Arcana.Journal.Grimoire.Cost.Recurring", upfront, MagicCostRules.Number(quote.Recurring.Amount),
                MagicCostRules.Number(quote.Recurring.Minutes));
        }

        internal static string Explain(string description, CostQuote quote)
        {
            if (!quote.Recurring.Active) return description;
            return description + "\n\n" + JournalText.Format("Arcana.Journal.Grimoire.Cost.Upkeep", MagicCostRules.Number(quote.Recurring.Amount),
                MagicCostRules.Number(quote.Recurring.Minutes));
        }
    }

    internal static class FairyDustSupply
    {
        internal const int MostCarried = 10;
        // Native SocialCallback.OnAskForFairyDustSuccess uses this EP7 object name.
        internal const string NativeName = "accessoryJarFairyDust";

        internal static int Count(Sim sim)
        {
            if (sim == null || sim.Inventory == null) return 0;
            int count = 0;
            foreach (FairyDust dust in sim.Inventory.FindAll<FairyDust>(false)) if (dust != null && !dust.HasBeenDestroyed) count++;
            return count;
        }

        internal static bool HasAny(Sim sim)
        {
            if (sim == null || sim.Inventory == null) return false;
            foreach (FairyDust dust in sim.Inventory.FindAll<FairyDust>(false))
                if (dust != null && !dust.HasBeenDestroyed) return true;
            return false;
        }

        internal static bool ConsumeOne(Sim sim)
        {
            if (sim == null || sim.Inventory == null) return false;
            foreach (FairyDust dust in sim.Inventory.FindAll<FairyDust>(false))
            {
                if (dust == null || dust.HasBeenDestroyed || !sim.Inventory.TryToRemove(dust)) continue;
                dust.Destroy();
                return true;
            }
            return false;
        }

        // Uses the exact object identifier granted by the vanilla Ask for Fairy Dust social.
        internal static bool CreateOne(Sim sim)
        {
            if (sim == null || sim.Inventory == null || Count(sim) >= MostCarried) return false;
            IGameObject made = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld(NativeName, ProductVersion.EP7);
            FairyDust dust = made as FairyDust;
            if (dust == null)
            {
                if (made != null) made.Destroy();
                JournalBootstrap.ReportOnce("Creating Fairy Dust", new InvalidOperationException("The native Fairy Dust object could not be created."));
                return false;
            }
            if (sim.Inventory.TryToAdd(dust)) return true;
            dust.Destroy();
            return false;
        }

    }

    internal static class FairyAbilityRules
    {
        internal static string CooldownKey(FairyAbility ability) { return "cooldown." + ability.Id; }

        internal static bool Unlocked(Sim actor, FairyAbility ability)
        {
            if (!FairyPower.IsFairy(actor) || ability == null) return false;
            CastingRules rules = MagicCasters.ReadRules(actor);
            return FairyAbilityCatalog.Unlocked(ability, rules.Rank, FairyProgressStore.Ledger.ReadCommitted(actor.SimDescription.SimDescriptionId));
        }

        // Committed access, cooldown, suppression and affordability, rechecked when the action actually runs.
        internal static bool Allows(Sim actor, FairyAbility ability, GameObject target, out string reason)
        {
            reason = null;
            if (!Unlocked(actor, ability)) return false;
            CastingRules rules = MagicCasters.ReadRules(actor);
            SpellKnowledgeSkill state = FairyPower.Read(actor.SimDescription, false);
            long ready = state == null ? 0L : state.Timer(CooldownKey(ability));
            if (ready > SimClock.CurrentTicks)
            {
                reason = ability.Id == CreateFairyDust.PowerId
                    ? JournalText.Format("Arcana.Fairy.Dust.Cooldown", actor.SimDescription.FirstName, TimeLeft(ready - SimClock.CurrentTicks))
                    : JournalText.Get("Arcana.Fairy.Cast.Cooldown");
                return false;
            }
            if (MagicSuppression.Blocks(actor, target))
            {
                reason = JournalText.Get("Arcana.Fairy.Cast.Suppressed");
                return false;
            }
            CostQuote quote = FairyCosts.Execution(actor, rules, ability);
            if (!quote.Affordable(MagicCasters.AvailablePower(actor, rules), rules.Capacity))
            {
                reason = JournalText.Get(quote.FullReserve ? "Arcana.Fairy.Cast.FullReserve" : "Arcana.Cast.NotEnoughPower");
                return false;
            }
            return true;
        }

        // Remaining time as hours then minutes, rounded up to the next whole minute.
        internal static string TimeLeft(long ticks)
        {
            int total = Math.Max(1, (int)Math.Ceiling(SimClock.ConvertFromTicks(ticks, TimeUnit.Minutes)));
            int hours = total / 60, minutes = total % 60;
            string hourText = hours == 1 ? JournalText.Get("Arcana.Common.Time.Hour") : JournalText.Format("Arcana.Common.Time.Hours", hours);
            string minuteText = minutes == 1 ? JournalText.Get("Arcana.Common.Time.Minute") : JournalText.Format("Arcana.Common.Time.Minutes", minutes);
            if (hours == 0) return minuteText;
            if (minutes == 0) return hourText;
            return JournalText.Format("Arcana.Common.Time.HoursAndMinutes", hourText, minuteText);
        }

        // Charges exactly once after success, consuming the pinch of dust only when it lowered the price.
        internal static float Charge(Sim actor, FairyAbility ability, CostQuote quote)
        {
            CastingRules rules = MagicCasters.ReadRules(actor);
            float spent = quote.Upfront > 0f ? FairyPower.Spend(actor, rules, quote.Upfront) : 0f;
            if (quote.DustApplied) FairyDustSupply.ConsumeOne(actor);
            if (ability.CooldownHours > 0f)
            {
                SpellKnowledgeSkill state = FairyPower.Read(actor.SimDescription, true);
                if (state != null) state.SetTimer(CooldownKey(ability), SimClock.CurrentTicks + SimClock.ConvertToTicks(ability.CooldownHours, TimeUnit.Hours));
            }
            return spent;
        }
    }

    // Native Fairy interactions are recognised by their runtime type names and untranslated social keys.
    internal static class FairyNativeBindings
    {
        private static readonly string[] StopWords = { "stop", "cancel", "deactivat", "turnoff", "dismiss", "endaura" };

        internal static string Key(InteractionDefinition native, string actionKey)
        {
            return native == null ? String.Empty : Normalize(native.GetType().FullName) + "|" + Normalize(actionKey);
        }

        internal static FairyAbility For(string key)
        {
            if (String.IsNullOrEmpty(key) || IsStop(key)) return null;
            foreach (FairyAbility ability in FairyAbilityCatalog.All)
                foreach (string token in ability.NativeTokens)
                    if (Matches(key, token)) return ability;
            return null;
        }

        internal static bool IsAuraStop(string key)
        {
            return !String.IsNullOrEmpty(key) && key.IndexOf("aura", StringComparison.Ordinal) >= 0 && IsStop(key);
        }

        private static bool IsStop(string key)
        {
            foreach (string word in StopWords) if (key.IndexOf(word, StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        internal static bool Matches(string key, string token)
        {
            foreach (string part in token.Split('+'))
                if (part.Length == 0 || key.IndexOf(part, StringComparison.Ordinal) < 0) return false;
            return true;
        }

        internal static string Normalize(string value)
        {
            StringBuilder result = new StringBuilder();
            if (value != null) foreach (char c in value) if (char.IsLetterOrDigit(c)) result.Append(char.ToLowerInvariant(c));
            return result.ToString();
        }
    }

    // Sustained auras: activation is paid by the cast, upkeep is a separate charge on its own Sim-time interval.
    internal static class FairyAuras
    {
        private const string Prefix = "aura.";

        internal static List<FairyAbility> Active(SpellKnowledgeSkill state)
        {
            List<FairyAbility> active = new List<FairyAbility>();
            if (state == null) return active;
            foreach (FairyAbility ability in FairyAbilityCatalog.All)
                if (ability.Upkeep.Active && state.Timer(Prefix + ability.Id) != 0) active.Add(ability);
            return active;
        }

        internal static void Started(Sim actor, FairyAbility ability, CastingRules rules)
        {
            SpellKnowledgeSkill state = FairyPower.Read(actor.SimDescription, true);
            if (state == null || !ability.Upkeep.Active) return;
            List<FairyAbility> active = Active(state);
            active.Remove(ability);
            while (active.Count >= rules.Fairy.AuraLimit)
            {
                state.SetTimer(Prefix + active[0].Id, 0);
                active.RemoveAt(0);
            }
            state.SetTimer(Prefix + ability.Id, SimClock.CurrentTicks + SimClock.ConvertToTicks(ability.Upkeep.Minutes, TimeUnit.Minutes));
        }

        internal static void Stopped(Sim actor)
        {
            SpellKnowledgeSkill state = actor == null ? null : FairyPower.Read(actor.SimDescription, false);
            if (state == null) return;
            foreach (FairyAbility ability in Active(state)) state.SetTimer(Prefix + ability.Id, 0);
        }

        // Each due interval is charged once; when it cannot be paid or magic is suppressed, the aura is ended instead of overdrawn.
        internal static void Upkeep(Sim actor, CastingRules rules)
        {
            SpellKnowledgeSkill state = FairyPower.Read(actor.SimDescription, false);
            if (state == null) return;
            long now = SimClock.CurrentTicks;
            foreach (FairyAbility ability in Active(state))
            {
                long due = state.Timer(Prefix + ability.Id);
                if (due > now) continue;
                CostQuote quote = FairyCosts.Quote(rules, ability, false);
                bool unlocked = FairyAbilityCatalog.Unlocked(ability, rules.Rank, FairyProgressStore.Ledger.ReadCommitted(actor.SimDescription.SimDescriptionId));
                if (!unlocked || MagicSuppression.Blocks(actor, null) || FairyPower.Get(actor, rules) + 0.005f < quote.Recurring.Amount)
                {
                    End(actor);
                    return;
                }
                FairyPower.Spend(actor, rules, quote.Recurring.Amount);
                state.SetTimer(Prefix + ability.Id, Math.Max(now, due) + SimClock.ConvertToTicks(ability.Upkeep.Minutes, TimeUnit.Minutes));
            }
        }

        // Queues the game's own aura stop action; the ledger is cleared either way so no further upkeep is taken.
        internal static void End(Sim actor)
        {
            Stopped(actor);
            if (actor.InteractionQueue == null) return;
            foreach (List<InteractionObjectPair> pairs in new List<InteractionObjectPair>[] { actor.SoloInteractions, actor.Interactions })
            {
                if (pairs == null) continue;
                foreach (InteractionObjectPair pair in pairs)
                {
                    FairyMenuDefinition menu = pair == null ? null : pair.InteractionDefinition as FairyMenuDefinition;
                    if (menu == null || !FairyNativeBindings.IsAuraStop(menu.BindingKey)) continue;
                    InteractionInstance stop = menu.Native.CreateInstance(actor, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    if (stop != null && actor.InteractionQueue.AddNext(stop)) return;
                }
            }
            JournalBootstrap.ReportOnce("Ending a Fairy aura", new InvalidOperationException("No native aura stop action was available."));
        }
    }

    // Successful tricks refund a share of the trickster's maximum power, limited per target and per Sim hour.
    internal static class FairyMischief
    {
        private const string RefundPrefix = "refund.";
        private const string LifespanPrefix = "lifespan.";

        internal static float Refund(Sim actor, GameObject target, CastingRules rules)
        {
            if (!rules.Fairy.LastLaugh || target == null || target == actor) return 0f;
            SpellKnowledgeSkill state = FairyPower.Read(actor.SimDescription, true);
            if (state == null) return 0f;
            long now = SimClock.CurrentTicks;
            long hour = SimClock.ConvertToTicks(1f, TimeUnit.Hours);
            string key = RefundPrefix + target.ObjectId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (state.Timer(key) > now) return 0f;
            if (now - state.FairyRefundStart >= hour)
            {
                state.FairyRefundStart = now;
                state.FairyRefundTotal = 0f;
            }
            float amount = Math.Min(FairyRules.LastLaughRefund * rules.Capacity, FairyRules.RefundHourlyCap - state.FairyRefundTotal);
            if (amount <= 0f) return 0f;
            state.SetTimer(key, now + hour);
            float gained = FairyPower.Change(actor, rules, amount, false);
            state.FairyRefundTotal += Math.Max(0f, gained);
            return gained;
        }

        // The World Undone adds a day of life per qualifying trick, once per target per hour and seven days per casting.
        internal static void ExtendLife(Sim actor, GameObject target, CastingRules rules)
        {
            if (!rules.Fairy.WorldUndone || target == null || target == actor) return;
            SpellKnowledgeSkill state = FairyPower.Read(actor.SimDescription, true);
            AgingState aging = actor.SimDescription.AgingState;
            if (state == null || aging == null || AgingManager.Singleton == null || !AgingManager.Singleton.Enabled) return;
            long now = SimClock.CurrentTicks;
            string key = LifespanPrefix + target.ObjectId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (state.Timer(key) > now || state.Value(FairyPower.LifespanKey) >= 7f) return;
            state.SetTimer(key, now + SimClock.ConvertToTicks(1f, TimeUnit.Hours));
            state.SetValue(FairyPower.LifespanKey, state.Value(FairyPower.LifespanKey) + 1f);
            aging.ExtendAgingState(1f);
        }

        // Changeling halts natural aging and The Last Laugh halves it, offsetting elapsed Sim days in place.
        internal static void SlowAging(Sim sim, CastingRules rules, float minutes)
        {
            float share = rules.Fairy.Changeling ? 1f : rules.Fairy.LastLaugh ? 0.5f : 0f;
            AgingState aging = sim.SimDescription.AgingState;
            if (share <= 0f || aging == null || AgingManager.Singleton == null || !AgingManager.Singleton.Enabled || aging.IsAgingInProgress()) return;
            aging.ExtendAgingState(share * minutes / (24f * 60f));
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using System;
    using System.Collections.Generic;
    using Sims3.Gameplay.Abstracts;
    using Sims3.Gameplay.Actors;
    using Sims3.Gameplay.Autonomy;
    using Sims3.Gameplay.Interactions;
    using Sims3.Gameplay.Pools;
    using Sims3.Gameplay.Skills;
    using Sims3.SimIFace;
    using Sims3.UI.Hud;

    // Runs a catalogued native Fairy action inside Arcana's transaction: recheck, run the native action, then charge once on success.
    public sealed class FairyAbilityCast : InteractionGameObjectHit<Sim, GameObject>, ICannotStartInPool
    {
        internal InteractionInstance Running;

        protected override bool Run()
        {
            Definition definition = InteractionDefinition as Definition;
            if (definition == null) return false;
            string key = FairyNativeBindings.Key(definition.Native, FairyMenu.ActionKey(definition.Native));
            FairyAbility ability = FairyNativeBindings.For(key);
            if (ability == null) return FairyNativeBindings.IsAuraStop(key) && RunStop(definition);
            string reason;
            if (!FairyAbilityRules.Allows(Actor, ability, Target, out reason)) return false;
            if ((ability.Tags & CostTags.Trick) != 0 && EnchantmentEffects.Resists(Target as Sim)) return false;
            CastingRules rules = MagicCasters.ReadRules(Actor);
            CostQuote quote = FairyCosts.Execution(Actor, rules, ability);
            if (!StartNative(definition)) return false;
            try
            {
                if (!Running.RunInteraction()) return false;
                FairyAbilityRules.Charge(Actor, ability, quote);
                rules = MagicCasters.ReadRules(Actor);
                if (ability.Upkeep.Active) FairyAuras.Started(Actor, ability, rules);
                if ((ability.Tags & CostTags.Trick) != 0)
                {
                    FairyMischief.Refund(Actor, Target, rules);
                    FairyMischief.ExtendLife(Actor, Target, rules);
                }
                return true;
            }
            finally
            {
                Running = null;
                FairyPower.PinNative(Actor);
            }
        }

        private bool RunStop(Definition definition)
        {
            if (!StartNative(definition)) return false;
            try
            {
                bool ran = Running.RunInteraction();
                if (ran) FairyAuras.Stopped(Actor);
                return ran;
            }
            finally
            {
                Running = null;
            }
        }

        private bool StartNative(Definition definition)
        {
            FairyPower.PinNative(Actor);
            InteractionInstanceParameters parameters = GetInteractionParameters().CloneForNewInteraction(definition.Native);
            parameters.SetInteractionObjectPair(new FairyMenuPair(definition.Native, Target, InteractionObjectPair.Tuning));
            Running = definition.Native.CreateInstanceFromParameters(ref parameters);
            if (Running == null) return false;
            Running.SelectedObjects = SelectedObjects;
            return true;
        }

        public override ThumbnailKey GetIconKey() { return OccultActionIcons.Thumbnail(Actor); }

        public sealed class Definition : InteractionDefinition<Sim, GameObject, FairyAbilityCast>, Sims3.Gameplay.Interactions.IHasTraitIcon, Sims3.Gameplay.Interactions.IHasMenuPathIcon
        {

            public Sims3.SimIFace.ResourceKey GetTraitIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }
            public Sims3.SimIFace.ResourceKey GetPathIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }

            internal readonly InteractionDefinition Native;

            internal Definition(InteractionDefinition native)
            {
                Native = native;
            }

            public override InteractionTestResult Test(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback tooltip)
            {
                FairyAbility ability = FairyNativeBindings.For(FairyNativeBindings.Key(Native, FairyMenu.ActionKey(Native)));
                string reason;
                if (ability != null && !FairyAbilityRules.Allows(parameters.Actor as Sim, ability, parameters.Target as GameObject, out reason))
                {
                    if (reason != null) tooltip = InteractionInstance.CreateTooltipCallback(reason);
                    return InteractionTestResult.Def_TestFailed;
                }
                InteractionInstanceParameters original = parameters.CloneForNewInteraction(Native);
                using(new NativePerkTestScope(MagicCasters.ReadRules(parameters.Actor as Sim).AllPerks,Native.GetType()))
                    return Native.Test(ref original, ref tooltip);
            }

            protected override bool Test(Sim actor, GameObject target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                return true;
            }

            public override string GetInteractionName(ref InteractionInstanceParameters parameters)
            {
                InteractionInstanceParameters original = parameters.CloneForNewInteraction(Native);
                return Native.GetInteractionName(ref original);
            }

            public override string[] GetPath(bool female)
            {
                return Native.GetPath(female);
            }
        }
    }

    // Removes only the native Fairy Magic skill threshold from catalogued actions; Arcana's rank and perk test replaces it.
    internal static class FairyTuning
    {
        private static readonly Dictionary<InteractionTuning, InteractionTuning> opened = new Dictionary<InteractionTuning, InteractionTuning>();

        internal static InteractionTuning Open(InteractionTuning tuning)
        {
            if (tuning == null || tuning.Availability == null || tuning.Availability.SkillThresholdType != SkillNames.FairyMagic) return tuning;
            if (opened.ContainsValue(tuning)) return tuning;
            InteractionTuning copy;
            if (opened.TryGetValue(tuning, out copy)) return copy;
            copy = (InteractionTuning)NativeSpellCosts.CloneMethod.Invoke(tuning, null);
            Availability availability = (Availability)NativeSpellCosts.CloneMethod.Invoke(tuning.Availability, null);
            availability.SkillThresholdType = SkillNames.None;
            copy.Availability = availability;
            opened.Add(tuning, copy);
            return copy;
        }

        internal static void Clear() { opened.Clear(); }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::Sims3.Gameplay;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.SimIFace;

    // Fairy-only presentation shared by conjuration powers. Each private graph's clip
    // events carry the glitter, dust and sound; the hidden native prop fills the graph's
    // prop role. Conjured items go straight to inventory once the animation completes.
    internal sealed class FairyConjuration : IDisposable
    {
        internal const string DustGraph = "arcana_conjurefairydust";
        internal const string ElfshotGraph = "arcana_elfshot";
        internal const string SeedGraph = "arcana_manifestseed";

        private readonly Sim actor;
        private ObjectGuid prop = ObjectGuid.InvalidObjectGuid;
        private bool steadyHead, lookAtsOff;
        internal StateMachineClient Graph;

        private FairyConjuration(Sim actor) { this.actor = actor; }

        internal static FairyConjuration Acquire(Sim actor) { return Acquire(actor, DustGraph); }

        internal static FairyConjuration Acquire(Sim actor, string graph)
        {
            FairyConjuration result = new FairyConjuration(actor);
            try
            {
                result.prop = GlobalFunctions.CreateProp(FairyDustSupply.NativeName, ProductVersion.EP7,
                    Vector3.OutOfWorld, 0, Vector3.UnitZ);
                if (result.prop != ObjectGuid.InvalidObjectGuid)
                {
                    result.HideProp();
                    result.Graph = StateMachineClient.Acquire(actor, graph, AnimationPriority.kAPDefault);
                    result.steadyHead = graph == SeedGraph || graph == ElfshotGraph || graph == EnchantCastPresentation.GraphName;
                    if (result.Graph != null) return result;
                }
                result.Dispose();
                return null;
            }
            catch { result.Dispose(); throw; }
        }

        // The seed clip is converted for the adult skeleton shared by teens through elders;
        // children keep the dust conjuration, which has its own child clip.
        internal static string SeedGraphFor(Sim actor)
        {
            return actor.SimDescription != null && actor.SimDescription.TeenOrAbove ? SeedGraph : DustGraph;
        }

        internal void Play() { Begin(); Finish(); }

        // The seed clip animates the head and face itself; native look-ats would turn the
        // head away during the clip and snap it back when the graph exits.
        internal void Begin()
        {
            if (steadyHead && !lookAtsOff && actor.LookAtManager != null)
            {
                actor.LookAtManager.DisableLookAts();
                lookAtsOff = true;
            }
            Graph.SetActor("x", actor);
            Graph.SetPropActor("apple", prop);
            Graph.EnterState("x", "Enter");
            HideProp();
        }

        internal void Finish() { Graph.RequestState(true, "x", "Exit"); }

        private void HideProp()
        {
            World.ObjectSetDoNotDrawModel(prop, true);
            World.ObjectSetOpacity(prop, 0f, 0f);
        }

        public void Dispose()
        {
            try
            {
                try
                {
                    StateMachineClient graph = Graph; Graph = null;
                    if (graph != null) graph.Dispose();
                }
                finally
                {
                    if (lookAtsOff)
                    {
                        lookAtsOff = false;
                        if (!actor.HasBeenDestroyed && actor.LookAtManager != null) actor.LookAtManager.EnableLookAts();
                    }
                }
            }
            finally
            {
                ObjectGuid old = prop; prop = ObjectGuid.InvalidObjectGuid;
                if (old != ObjectGuid.InvalidObjectGuid) Simulator.DestroyObject(old);
            }
        }
    }
}
