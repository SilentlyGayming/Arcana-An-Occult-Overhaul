namespace Arcana
{
    using global::System;
    using global::System.Collections.Generic;
    using global::System.Globalization;
    using global::System.Reflection;
    using global::Sims3.Gameplay;
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.Controllers;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Interfaces;
    using global::Sims3.Gameplay.Objects;
    using global::Sims3.Gameplay.Objects.FoodObjects;
    using global::Sims3.Gameplay.Objects.Gardening;
    using global::Sims3.Gameplay.Objects.Miscellaneous;
    using global::Sims3.Gameplay.Socializing;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;
    using global::Sims3.UI;
    using global::Sims3.UI.Hud;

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

        internal FairyAbility WithCost(float baseCost)
        {
            FairyAbility priced = new FairyAbility(Id, Rank, PerkKey, baseCost, Custom);
            if (baseCost >= 0f && Charge == ChargeKind.Fixed) priced.Charge = ChargeKind.Fixed;
            priced.Tags = Tags; priced.Upkeep = Upkeep; priced.CooldownHours = CooldownHours; priced.NativeTokens = NativeTokens;
            return priced;
        }
    }

    internal static class FairyAbilityCatalog
    {
        // Ranks and perk keys belong to Arcana; a cost of -1 means the current maximum, and Fixed
        // costs ignore discounts.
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

            return rank >= ability.Rank;
        }

        internal static List<GrimoireEntry> Entries(SimIdentity identity)
        {
            List<GrimoireEntry> result = new List<GrimoireEntry>();
            if (identity == null || identity.Description == null) return result;
            Rank rank;
            if (!FairyRankReader.TryRead(identity.Description, out rank)) rank = Rank.Novice;
            PerkRecord perks = FairyProgressStore.Ledger.ReadCommitted(identity.Description);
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
                AbilityDetails.Finish(entry, ability.Id == "project_emotion" && perks != null && perks.TierOf("KindredSpirits") > 0
                    ? AbilityDetails.Hours(ProjectEmotion.RoomHours) : AbilityDetails.FairyDuration(ability.Id));
                entry.Requirement = FairyCosts.Explain(entry.Requirement, quote);
                result.Add(entry);
            }
            return result;
        }
    }

    internal static class FairyDustSupply
    {
        internal const int MostCarried = 10;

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

        internal static void ExtendLife(Sim actor, GameObject target, CastingRules rules)
        {
            if (!rules.Fairy.WorldUndone || target == null || target == actor) return;
            SpellKnowledgeSkill state = FairyPower.Read(actor.SimDescription, true);
            AgingState aging = actor.SimDescription.AgingState;
            if (state == null || aging == null || !actor.SimDescription.AgingEnabled || AgingManager.Singleton == null || !AgingManager.Singleton.Enabled || aging.IsAgingInProgress()) return;
            long now = SimClock.CurrentTicks;
            string key = LifespanPrefix + target.ObjectId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (state.Timer(key) > now || state.Value(FairyPower.LifespanKey) >= 7f) return;
            aging.ExtendAgingState(1f);
            state.SetTimer(key, now + SimClock.ConvertToTicks(1f, TimeUnit.Hours));
            state.SetValue(FairyPower.LifespanKey, state.Value(FairyPower.LifespanKey) + 1f);
        }

        internal static void SlowAging(Sim sim, CastingRules rules, float minutes)
        {
            float share = rules.Fairy.Changeling ? 1f : rules.Fairy.LastLaugh ? 0.5f : 0f;
            AgingState aging = sim.SimDescription.AgingState;
            if (share <= 0f || aging == null || !sim.SimDescription.AgingEnabled || AgingManager.Singleton == null || !AgingManager.Singleton.Enabled || aging.IsAgingInProgress()) return;
            aging.ExtendAgingState(share * minutes / (24f * 60f));
        }
    }

    // Paired socials must run directly in the queue so the receiving Sim recognizes its linked
    // interaction.
    internal static class FairyQueuedSocial
    {
        internal delegate bool SocialAction();

        internal static bool Run(Sim actor, Sim target, InteractionInstance interaction, SocialAction runSocial)
        {
            FairyAbility ability;
            CostQuote quote;
            if (!Begin(actor, target, interaction, out ability, out quote)) return false;
            try
            {
                bool ran = runSocial();
                if (ran) Complete(actor, target, interaction, ability, quote);
                return ran;
            }
            finally { FairyPower.PinNative(actor); }
        }

        internal static InteractionInstance Create(ref InteractionInstanceParameters parameters)
        {
            InteractionDefinition native = parameters.InteractionDefinition;
            FairyAbility ability = FairyNativeBindings.For(native, parameters.Target);
            if (ability == null) return null;
            InteractionInstance result;
            if (native is OccultFairy.FairySocialPlayTrick.Definition)
            {
                // Read the native initialized fields rather than duplicating EA's
                // type-to-animation selection. The temporary instance is never queued.
                OccultFairy.FairySocialPlayTrick template = native.CreateInstanceFromParameters(ref parameters) as OccultFairy.FairySocialPlayTrick;
                if (template == null) return null;
                result = new ArcanaQueuedTrick(template);
                result.Init(ref parameters);
                result.PosturePreconditions = template.PosturePreconditions;
            }
            else
            {
                // BestowFairyGift.Definition inherits the SocialInteractionA
                // factory: its actual native interaction is SocialInteractionA.
                InteractionInstance template = native.CreateInstanceFromParameters(ref parameters);
                if (!(template is Sims3.Gameplay.Socializing.SocialInteractionA)) return null;
                result = new ArcanaQueuedGift();
                result.Init(ref parameters);
                result.PosturePreconditions = template.PosturePreconditions;
            }
            result.ConfigureInteraction();
            return result;
        }

        internal static bool Test(InteractionInstance interaction)
        {
            InteractionInstanceParameters parameters = interaction.GetInteractionParameters();
            GreyedOutTooltipCallback tooltip = null;
            return FairyMenuDefinition.TestNative(interaction.InteractionDefinition, ref parameters, ref tooltip) == InteractionTestResult.Pass;
        }
        internal static bool Begin(Sim actor, Sim target, InteractionInstance interaction, out FairyAbility ability, out CostQuote quote)
        {
            ability = FairyNativeBindings.For(interaction.InteractionDefinition, target);
            quote = default(CostQuote);
            string reason;
            if (!MagicLifecycle.CastingInstalled || ability == null || interaction.Cancelled
                || !FairyTrickAutonomy.Allows(actor, ability, target, interaction.Autonomous || interaction.EffectivelyAutonomous)
                || !FairyAbilityRules.Allows(actor, ability, target, out reason)
                || ((ability.Tags & CostTags.Trick) != 0 && EnchantmentEffects.Resists(actor, target, interaction))) return false;
            FairyPower.PinNative(actor);
            quote = FairyCosts.Execution(actor, MagicCasters.ReadRules(actor), ability);
            return true;
        }
        internal static void Complete(Sim actor, Sim target, InteractionInstance interaction, FairyAbility ability, CostQuote quote)
        {
            FairyAbilityRules.Charge(actor, ability, quote);
            if ((ability.Tags & CostTags.Trick) != 0 && FairyNativeBindings.SuccessfulTrick(interaction))
            {
                CastingRules rules = MagicCasters.ReadRules(actor);
                FairyMischief.Refund(actor, target, rules);
                FairyMischief.ExtendLife(actor, target, rules);
            }
        }
    }

    [Persistable]
    public sealed class ArcanaQueuedTrick : OccultFairy.FairySocialPlayTrick
    {
        public ArcanaQueuedTrick() { }
        internal ArcanaQueuedTrick(OccultFairy.FairySocialPlayTrick template)
        {
            // Copy only the two animation fields initialized by EA's factory, never the interaction's
            // queue state.
            Type type = typeof(OccultFairy.FairySocialPlayTrick);
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            mFairyTrickType = (OccultFairy.FairySocialPlayTrick.FairyTrickType)type.GetField("mFairyTrickType", flags).GetValue(template);
            mJazzGraphName = (string)type.GetField("mJazzGraphName", flags).GetValue(template);
        }
        public override bool Test() { return FairyQueuedSocial.Test(this); }
        public override ThumbnailKey GetIconKey() { return OccultActionIcons.Thumbnail(Actor); }
        protected override bool Run()
        {
            return FairyQueuedSocial.Run(Actor, Target, this, delegate { return base.Run(); });
        }
    }

    [Persistable]
    public sealed class ArcanaQueuedGift : Sims3.Gameplay.Socializing.SocialInteractionA
    {
        public override bool Test() { return FairyQueuedSocial.Test(this); }
        public override ThumbnailKey GetIconKey() { return OccultActionIcons.Thumbnail(Actor); }
        protected override bool Run()
        {
            return FairyQueuedSocial.Run(Actor, Target, this, delegate { return base.Run(); });
        }
    }

    public sealed class FairyAbilityCast : InteractionGameObjectHit<Sim, GameObject>
    {
        internal InteractionInstance Running;

        protected override bool Run()
        {
            Definition definition = InteractionDefinition as Definition;
            if (definition == null || definition.Native == null || !MagicLifecycle.CastingInstalled || !FairyPower.IsFairy(Actor)) return false;
            FairyAbility ability = FairyNativeBindings.For(definition.Native, Target);
            if (ability == null) return FairyNativeBindings.IsAuraStop(definition.Native) && RunStop(definition);
            string reason;
            if (!FairyTrickAutonomy.Allows(Actor, ability, Target as Sim, Autonomous || EffectivelyAutonomous)) return false;
            if (!FairyAbilityRules.Allows(Actor, ability, Target, out reason)) return false;
            if ((ability.Tags & CostTags.Trick) != 0 && EnchantmentEffects.Resists(Actor, Target as Sim, this)) return false;
            CastingRules rules = MagicCasters.ReadRules(Actor);
            CostQuote quote = FairyCosts.Execution(Actor, rules, ability);
            FairyAuraAddition scope = null;
            bool aura = ability.Upkeep.Active;
            bool committed = false;
            if (aura && rules.Fairy.AuraLimit > 1 && FairyAuras.Active(Actor).Count > 0)
            {
                scope = FairyAuraAddition.Open(Actor, ability);
                if (scope == null)
                {
                    JournalBootstrap.ReportOnce("Starting a concurrent Fairy aura", new InvalidOperationException("Native projecting buff template is unavailable or replaced."));
                    return false;
                }
            }
            try
            {
                if (!StartNative(definition)) return false;
                if (!NativeWrapperExecution.Run(Actor, this, Running)) return false;
                rules = MagicCasters.ReadRules(Actor);
                if (aura)
                {
                    float required = quote.DustApplied && !FairyDustSupply.HasAny(Actor)
                        ? quote.Upfront / (1f - MagicCostRules.DustDiscount) : quote.Upfront;
                    if (Cancelled || MagicSuppression.Blocks(Actor, null) || !FairyAbilityRules.Unlocked(Actor, ability)
                        || MagicCasters.AvailablePower(Actor, rules) + 0.005f < required
                        || !FairyAuras.Started(Actor, ability, rules)) return false;
                }
                FairyAbilityRules.Charge(Actor, ability, quote);
                committed = true;
                rules = MagicCasters.ReadRules(Actor);
                if ((ability.Tags & CostTags.Trick) != 0 && FairyNativeBindings.SuccessfulTrick(Running))
                {
                    FairyMischief.Refund(Actor, Target, rules);
                    FairyMischief.ExtendLife(Actor, Target, rules);
                }
                return true;
            }
            finally
            {
                try
                {
                    if (scope != null) scope.Dispose();
                    if (aura && !committed && Actor != null && !Actor.HasBeenDestroyed) FairyAuras.Stop(Actor, ability);
                }
                catch (ResetException) { throw; }
                catch (Exception error) { JournalBootstrap.ReportOnce("Cleaning up a Fairy aura cast", error); }
                finally
                {
                    Running = null;
                    FairyPower.PinNative(Actor);
                }
            }
        }

        private bool RunStop(Definition definition)
        {
            if (definition.StopAbilityId != null)
            {
                FairyAbility ability = FairyAbilityCatalog.Find(definition.StopAbilityId);
                InteractionInstanceParameters parameters = GetInteractionParameters();
                GreyedOutTooltipCallback tooltip = null;
                if (Cancelled || Actor != Target || ability == null || !FairyAuras.Active(Actor).Contains(ability)
                    || FairyMenuDefinition.TestNative(definition.Native, ref parameters, ref tooltip) != InteractionTestResult.Pass) return false;
                return FairyAuras.Stop(Actor, ability);
            }
            if (!StartNative(definition)) return false;
            try
            {
                bool ran = NativeWrapperExecution.Run(Actor, this, Running);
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

            InteractionDefinition native = definition.Native;
            InteractionInstanceParameters original = GetInteractionParameters();
            InteractionInstanceParameters parameters = NativeWrapperPairs.Rebind(ref original, native,
                FairyTuning.Open(InteractionObjectPair.Tuning ?? new InteractionObjectPair(native, Target).Tuning), false);
            Running = native.CreateInstanceFromParameters(ref parameters);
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
            internal readonly string StopAbilityId;
            internal readonly bool StopGrouped;

            internal Definition(InteractionDefinition native)
            {
                Native = native;
            }

            internal Definition(InteractionDefinition native, string stopAbilityId, bool grouped)
            {
                Native = native; StopAbilityId = stopAbilityId; StopGrouped = grouped;
            }

            public override InteractionTestResult Test(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback tooltip)
            {
                if (Native == null || !MagicLifecycle.CastingInstalled || !FairyPower.IsFairy(parameters.Actor as Sim))
                    return InteractionTestResult.Def_TestFailed;
                if (StopAbilityId != null && !FairyAuras.Active(parameters.Actor as Sim).Contains(FairyAbilityCatalog.Find(StopAbilityId)))
                    return InteractionTestResult.Def_TestFailed;
                return FairyMenuDefinition.TestNative(Native, ref parameters, ref tooltip);
            }

            protected override bool Test(Sim actor, GameObject target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                return true;
            }

            public override string GetInteractionName(ref InteractionInstanceParameters parameters)
            {
                if (Native == null) return String.Empty;
                if (StopAbilityId != null) return JournalText.Format("Arcana.Fairy.Aura.Stop", FairyPowerGate.Name(StopAbilityId));
                InteractionInstanceParameters original = parameters.CloneForNewInteraction(Native);
                return Native.GetInteractionName(ref original);
            }

            public override string[] GetPath(bool female)
            {
                if (Native == null) return new string[0];
                if (StopAbilityId != null) return FairyMenuRules.Path(Native.GetPath(female), JournalText.Get("Arcana.Fairy.Menu"), StopGrouped, false);
                return Native.GetPath(female);
            }
        }
    }

    // Clip events supply conjuration effects; the hidden native prop fills the graph's prop role.
    internal sealed class FairyConjuration : IDisposable
    {
        internal static void Release(ref FairyConjuration presentation, ref StateMachineClient machine)
        {
            FairyConjuration previous = presentation;
            presentation = null;
            machine = null;
            if (previous != null) previous.Dispose();
        }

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

    internal static class FairyMenuRules
    {
        private static readonly string[] TrickKeys = {
            "hothead", "chatteringteeth", "tummytwister", "goldandtoads", "skivvies", "innerbeauty"
        };

        internal static bool IsFairyAction(string typeName, string actionKey)
        {
            // Match native types and untranslated social keys, never the localized caption.
            if (string.IsNullOrEmpty(typeName) || !typeName.StartsWith("Sims3.Gameplay.", StringComparison.Ordinal)) return false;
            if (typeName.IndexOf("Fairy", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (typeName == "Sims3.Gameplay.Actors.Sim+ICanFly+Definition") return true;
            string key = NativeText.Normalize(actionKey);
            if (key.IndexOf("fairy", StringComparison.Ordinal) >= 0) return true;
            foreach (string trick in TrickKeys) if (key == trick) return true;
            return false;
        }

        internal static string[] Path(string[] native, string root, bool grouped, bool social)
        {
            // Fairy tricks belong directly under Fairy, rather than Fairy > Friendly/Mean.
            return Path(grouped && social ? null : native, root, grouped);
        }

        internal static string[] Path(string[] native, string root, bool grouped)
        {
            if (!grouped) return native;
            if (native != null && native.Length > 0 && native[0] == root) return (string[])native.Clone();
            List<string> path = new List<string>();
            path.Add(root);
            if (native != null) foreach (string part in native) if (!string.IsNullOrEmpty(part)) path.Add(part);
            return path.ToArray();
        }
    }

    internal static class FairyMenu
    {
        private const BindingFlags InstanceMembers = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        private static readonly Dictionary<Type, MemberInfo> actionMembers = new Dictionary<Type, MemberInfo>();
        private const int FullReconcileBeats = 12; // one Sim-hour at the existing five-minute cadence
        private static int reconcileBeat;
        private static bool lastCastingInstalled;
        private static readonly Dictionary<ulong, MenuStamp> registered = new Dictionary<ulong, MenuStamp>();

        private sealed class MenuStamp
        {
            internal WeakReference Target;
            internal WeakReference Normal, Solo;
            internal int NormalCount, SoloCount;
        }

        private static int Count(List<InteractionObjectPair> list) { return list == null ? -1 : list.Count; }

        internal static void ClearRegistration()
        {
            registered.Clear();
            reconcileBeat = 0;
            lastCastingInstalled = MagicLifecycle.CastingInstalled;
        }

        internal static void Reconcile(Sim[] sims)
        {
            bool installed = MagicLifecycle.CastingInstalled;
            bool full = ++reconcileBeat >= FullReconcileBeats || lastCastingInstalled != installed;
            if (full) ClearRegistration();
            foreach (Sim sim in sims)
            {
                if (sim == null || sim.HasBeenDestroyed) continue;
                MenuStamp stamp;
                if (full || sim.SimDescription == null
                    || !registered.TryGetValue(sim.SimDescription.SimDescriptionId, out stamp)
                    || !object.ReferenceEquals(stamp.Target.Target, sim)
                    || !object.ReferenceEquals(stamp.Normal.Target, sim.Interactions)
                    || !object.ReferenceEquals(stamp.Solo.Target, sim.SoloInteractions)
                    || stamp.NormalCount != Count(sim.Interactions) || stamp.SoloCount != Count(sim.SoloInteractions))
                    Install(sim);
            }
        }

        internal static string ActionKey(InteractionDefinition native)
        {
            if (native == null) return null;
            Type type = native.GetType();
            MemberInfo member;
            if (!actionMembers.TryGetValue(type, out member))
            {
                for (Type current = type; current != null && member == null; current = current.BaseType)
                {
                    foreach (string name in new[] { "ActionKey", "mActionKey" })
                    {
                        FieldInfo field = current.GetField(name, InstanceMembers);
                        if (field != null && field.FieldType == typeof(string)) { member = field; break; }
                        PropertyInfo property = current.GetProperty(name, InstanceMembers);
                        if (property != null && property.PropertyType == typeof(string) && property.GetIndexParameters().Length == 0)
                        { member = property; break; }
                    }
                }
                actionMembers[type] = member;
            }
            FieldInfo stored = member as FieldInfo;
            if (stored != null) return stored.GetValue(native) as string;
            PropertyInfo accessor = member as PropertyInfo;
            return accessor == null ? null : accessor.GetValue(native, null) as string;
        }

        private static bool Candidate(InteractionDefinition native, IGameObject target)
        {
            if (!FairyNativeBindings.NativeType(native)) return false;
            // Ordinary EA socials must remain native: their category, context,
            // scoring and dynamic expansion are not magical ability gates.
            return native is OccultFairy.FairyPester.Definition || FairyNativeBindings.IsKnownFamily(native) || FairyNativeBindings.For(native, target) != null;
        }

        internal static InteractionDefinition Wrap(InteractionDefinition native, IGameObject target)
        {
            if (!Candidate(native, target)) return native;
            return Make(native, !(native is OccultFairy.FairyPester.Definition));
        }
        private static InteractionDefinition Make(InteractionDefinition native, bool grouped)
        {
            if (FairyNativeBindings.IsTrap(native)) return new TrapFairyMenuDefinition(native, grouped);
            bool solo = native is ISoloInteractionDefinition;
            bool fire = native is IUsableDuringFire;
            if (solo && fire) return new SoloFireFairyMenuDefinition(native, grouped);
            if (solo) return new SoloFairyMenuDefinition(native, grouped);
            if (fire) return new FireFairyMenuDefinition(native, grouped);
            return new FairyMenuDefinition(native, grouped);
        }

        internal static void Install(Sim target)
        {
            if (target == null || target.HasBeenDestroyed) return;
            Replace(target.Interactions, true);
            Replace(target.SoloInteractions, true);
            if (target.SimDescription != null)
            {
                MenuStamp stamp = new MenuStamp();
                stamp.Target = new WeakReference(target);
                stamp.Normal = new WeakReference(target.Interactions);
                stamp.Solo = new WeakReference(target.SoloInteractions);
                stamp.NormalCount = Count(target.Interactions);
                stamp.SoloCount = Count(target.SoloInteractions);
                registered[target.SimDescription.SimDescriptionId] = stamp;
            }
        }

        internal static void InstallObject(GameObject target)
        {
            if (target == null || target.HasBeenDestroyed || target is Sim) return;
            Replace(target.Interactions, false);
        }

        private static void Replace(List<InteractionObjectPair> pairs, bool sim)
        {
            if (pairs == null) return;
            for (int i = 0; i < pairs.Count; i++)
            {
                InteractionObjectPair pair = pairs[i];
                if (pair == null || pair.Target == null) continue;
                FairyMenuDefinition previous = pair.InteractionDefinition as FairyMenuDefinition;
                InteractionDefinition native = previous == null ? pair.InteractionDefinition : previous.Native;
                if (native == null) continue;
                bool bound = FairyNativeBindings.For(native, pair.Target) != null;
                bool wrap = MagicLifecycle.CastingInstalled && Candidate(native, pair.Target) && (sim || bound);
                if (!wrap)
                {
                    if (previous != null) pairs[i] = new InteractionObjectPair(native, pair.Target);
                    continue;
                }
                if (previous != null && (!FairyNativeBindings.IsTrap(native) || previous is TrapFairyMenuDefinition)) continue;
                InteractionDefinition wrapped = sim ? Wrap(native, pair.Target) : WrapUngrouped(native);
                InteractionTuning tuning = previous == null ? pair.Tuning : new InteractionObjectPair(native, pair.Target).Tuning;
                pairs[i] = new FairyMenuPair(wrapped, pair.Target, FairyNativeBindings.IsWing(native) ? FairyTuning.OpenWings(tuning) : bound ? FairyTuning.Open(tuning) : tuning);
            }
        }

        internal static InteractionDefinition WrapUngrouped(InteractionDefinition native) { return Make(native, false); }
        internal static void Clear() { ClearRegistration(); actionMembers.Clear(); FairyNativeBindings.Clear(); }
    }

    internal sealed class FairyMenuPair : InteractionObjectPair
    {
        internal FairyMenuPair(InteractionDefinition definition, IGameObject target, InteractionTuning tuning)
            : base(definition, target, tuning) { }
    }

    [Persistable]
    internal class FairyMenuDefinition : InteractionDefinition, IHasTraitIcon, IHasMenuPathIcon, IOverridesVisualType
    {
        internal InteractionDefinition Native;
        internal bool Grouped;
        internal FairyMenuDefinition(InteractionDefinition native, bool grouped) { Native = native; Grouped = grouped; }

        public InteractionVisualTypes GetVisualType
        {
            get { IOverridesVisualType provider = Native as IOverridesVisualType; return provider == null ? InteractionVisualTypes.Standard : provider.GetVisualType; }
        }
        public ResourceKey GetTraitIcon(Sim sim, GameObject target)
        { return OccultActionIcons.For(sim); }
        public ResourceKey GetPathIcon(Sim sim, GameObject target)
        { return OccultActionIcons.For(sim); }
        public string[] GetPath(bool female)
        {
            if (Native == null) return new string[0];
            if (Grouped && FairyNativeBindings.IsWing(Native))
            {
                string root = JournalText.Get("Arcana.Fairy.Menu");
                string customization = JournalText.Get("Arcana.Fairy.WingCustomization");
                return Native is OccultFairy.SetWingColor.Definition
                    ? new[] { root, customization, JournalText.Get("Arcana.Fairy.WingColor") }
                    : new[] { root, customization };
            }
            string type = Native.GetType().FullName;
            bool social = type != null && type.IndexOf(".Socializing.", StringComparison.Ordinal) >= 0;
            return FairyMenuRules.Path(Native.GetPath(female), JournalText.Get("Arcana.Fairy.Menu"), Grouped, social);
        }
        public string GetInteractionName(IActor actor, IGameObject target, InteractionObjectPair pair)
        {
            if (Native == null) return String.Empty;
            if (Grouped && FairyNativeBindings.IsWing(Native) && !(Native is OccultFairy.SetWingColor.Definition))
                return JournalText.Get("Arcana.Fairy.WingShape");
            return Native.GetInteractionName(actor, target, new InteractionObjectPair(Native, target));
        }
        public string GetInteractionName(ref InteractionInstanceParameters parameters)
        {
            if (Native == null) return String.Empty;
            if (Grouped && FairyNativeBindings.IsWing(Native) && !(Native is OccultFairy.SetWingColor.Definition))
                return JournalText.Get("Arcana.Fairy.WingShape");
            InteractionInstanceParameters original = parameters.CloneForNewInteraction(Native);
            return Native.GetInteractionName(ref original);
        }
        private static bool Governs(InteractionDefinition native, IActor actor, IGameObject target)
        {
            return MagicLifecycle.CastingInstalled && FairyPower.IsFairy(actor as Sim)
                && (FairyNativeBindings.For(native, target) != null || FairyNativeBindings.IsAuraStop(native));
        }
        internal static bool WingRankAllowed(Sim actor)
        {
            if (actor == null || actor.SimDescription == null || !MagicCasters.HasOccult(actor, OccultTypes.Fairy)) return false;

            Rank rank;
            return FairyRankReader.TryRead(actor.SimDescription, out rank) && rank >= Rank.HighWitch;
        }
        private static bool WingsAllowed(InteractionDefinition native, Sim actor)
        {
            return !MagicLifecycle.CastingInstalled || !FairyNativeBindings.IsWing(native) || WingRankAllowed(actor);
        }
        private static InteractionDefinition WingImplementation(InteractionDefinition native)
        {
            OccultFairy.SetWingColor.Definition color = native as OccultFairy.SetWingColor.Definition;
            return MagicLifecycle.CastingInstalled && color != null ? new RankedFairyWingColorDefinition(color) : native;
        }
        private static InteractionTuning TuningFor(InteractionDefinition native, IGameObject target, IActor actor, InteractionTuning incoming)
        {
            if (native == null || target == null) return null;
            InteractionTuning original = new InteractionObjectPair(native, target).Tuning;
            if (MagicLifecycle.CastingInstalled && FairyNativeBindings.IsWing(native)) return FairyTuning.OpenWings(original ?? incoming);
            if (!Governs(native, actor, target)) return original;
            return FairyTuning.Open(incoming ?? original);
        }
        private static bool TrickAutonomyAllowed(InteractionDefinition native, IActor actor, IGameObject target, bool autonomous)
        {
            return !autonomous || !MagicLifecycle.CastingInstalled
                || FairyTrickAutonomy.Allows(actor as Sim, FairyNativeBindings.For(native, target), target as Sim, true);
        }
        internal static InteractionTestResult TestNative(InteractionDefinition native, ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback tooltip)
        {
            if (native == null || parameters.Actor == null || parameters.Target == null) return InteractionTestResult.Def_TestFailed;
            Sim actor = parameters.Actor as Sim;
            if (!WingsAllowed(native, actor)) return InteractionTestResult.Def_TestFailed;
            if (MagicLifecycle.CastingInstalled && FairyNativeBindings.IsWing(native) && (parameters.Autonomous || parameters.EffectivelyAutonomous))
                return InteractionTestResult.Def_TestFailed;
            if (!TrickAutonomyAllowed(native, parameters.Actor, parameters.Target, parameters.Autonomous || parameters.EffectivelyAutonomous))
            {
                tooltip = null;
                return InteractionTestResult.Def_TestFailed;
            }
            bool governs = Governs(native, actor, parameters.Target);
            FairyAbility ability = governs ? FairyNativeBindings.For(native, parameters.Target) : null;
            if (ability != null)
            {
                string reason;
                if (!FairyAbilityRules.Allows(actor, ability, parameters.Target as GameObject, out reason))
                {
                    if (reason != null) tooltip = InteractionInstance.CreateTooltipCallback(reason);
                    return InteractionTestResult.Def_TestFailed;
                }
                FairyPower.PinNative(actor);
            }
            InteractionDefinition test = WingImplementation(FairyNativeBindings.TestDefinition(native, ability));
            InteractionTuning incoming = parameters.InteractionObjectPair == null ? null : parameters.InteractionObjectPair.Tuning;
            InteractionInstanceParameters original = NativeWrapperPairs.Rebind(ref parameters, test,
                TuningFor(native, parameters.Target, actor, incoming), false);
            using (FairyNativeBindings.TestScope(test, ability)) return test.Test(ref original, ref tooltip);
        }
        public InteractionTestResult Test(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback tooltip)
        { return TestNative(Native, ref parameters, ref tooltip); }
        public void AddInteractions(InteractionObjectPair pair, IActor actor, List<InteractionObjectPair> results)
        {
            if (Native == null || pair == null || pair.Target == null || !WingsAllowed(Native, actor as Sim)) return;
            List<InteractionObjectPair> expanded = new List<InteractionObjectPair>();
            Native.AddInteractions(new InteractionObjectPair(Native, pair.Target), actor, expanded);
            foreach (InteractionObjectPair item in expanded)
            {
                if (item == null || item.InteractionDefinition == null || item.Target == null) continue;
                InteractionDefinition native = item.InteractionDefinition;
                // EA expands Playful Pester twice: Friendly and Special > Fairy.
                // Keep the Friendly copy only, using EA's own single-component path.
                if (native is OccultFairy.FairyPester.Definition)
                {
                    Sim sim = actor as Sim;
                    string[] path = native.GetPath(sim != null && sim.IsFemale);
                    if (path == null || path.Length != 1) continue;
                }
                if (Governs(native, actor, item.Target) && FairyNativeBindings.IsAuraStop(native))
                {
                    foreach (FairyAbility aura in FairyAuras.Active(actor as Sim))
                        results.Add(new FairyMenuPair(new FairyAbilityCast.Definition(native, aura.Id, Grouped), item.Target, item.Tuning));
                    continue;
                }
                FairyAbility ability = FairyNativeBindings.For(native, item.Target);
                if (Governs(native, actor, item.Target) && ability != null && ability.Upkeep.Active && FairyAuras.Active(actor as Sim).Contains(ability)) continue;
                bool bound = ability != null;
                InteractionDefinition wrapped = !MagicLifecycle.CastingInstalled ? native : item.Target is Sim ? FairyMenu.Wrap(native, item.Target)
                    : bound ? FairyMenu.WrapUngrouped(native) : native;
                InteractionTuning tuning = MagicLifecycle.CastingInstalled && FairyNativeBindings.IsWing(native)
                    ? FairyTuning.OpenWings(item.Tuning) : Governs(native, actor, item.Target) ? FairyTuning.Open(item.Tuning) : item.Tuning;
                results.Add(new FairyMenuPair(wrapped, item.Target, tuning));
            }
        }
        public InteractionInstance CreateInstanceFromParameters(ref InteractionInstanceParameters parameters)
        {
            if (Native == null || parameters.Actor == null || parameters.Target == null || !WingsAllowed(Native, parameters.Actor as Sim)) return null;
            if (MagicLifecycle.CastingInstalled && FairyNativeBindings.IsWing(Native) && (parameters.Autonomous || parameters.EffectivelyAutonomous)) return null;
            if (!TrickAutonomyAllowed(Native, parameters.Actor, parameters.Target, parameters.Autonomous || parameters.EffectivelyAutonomous)) return null;
            InteractionTuning incoming = parameters.InteractionObjectPair == null ? null : parameters.InteractionObjectPair.Tuning;
            if (Governs(Native, parameters.Actor, parameters.Target) && FairyNativeBindings.IsPairedSocial(Native))
            {
                InteractionInstanceParameters social = NativeWrapperPairs.Rebind(ref parameters, Native,
                    TuningFor(Native, parameters.Target, parameters.Actor, incoming), true);
                return FairyQueuedSocial.Create(ref social);
            }
            InteractionDefinition implementation = Governs(Native, parameters.Actor, parameters.Target) ? (InteractionDefinition)new FairyAbilityCast.Definition(Native) : WingImplementation(Native);
            InteractionInstanceParameters original = NativeWrapperPairs.Rebind(ref parameters, implementation,
                TuningFor(Native, parameters.Target, parameters.Actor, incoming), true);
            return implementation.CreateInstanceFromParameters(ref original);
        }
        public InteractionInstance CreateInstance(IGameObject target, IActor actor, InteractionPriority priority, bool autonomous, bool cancellable)
        {
            if (Native == null || target == null || actor == null || !WingsAllowed(Native, actor as Sim)) return null;
            if (MagicLifecycle.CastingInstalled && FairyNativeBindings.IsWing(Native) && autonomous) return null;
            if (!TrickAutonomyAllowed(Native, actor, target, autonomous)) return null;
            if (!Governs(Native, actor, target) && !(MagicLifecycle.CastingInstalled && FairyNativeBindings.IsWing(Native)))
                return WingImplementation(Native).CreateInstance(target, actor, priority, autonomous, cancellable);
            InteractionInstanceParameters parameters = new InteractionInstanceParameters(new InteractionObjectPair(Native, target), actor, priority, autonomous, cancellable);
            return CreateInstanceFromParameters(ref parameters);
        }
        public InteractionInstance CreateInstanceWithCallbacks(IGameObject target, IActor actor, InteractionPriority priority, bool autonomous,
            bool cancellable, Callback started, Callback completed, Callback failed)
        {
            if (Native == null || target == null || actor == null || !WingsAllowed(Native, actor as Sim)) return null;
            if (MagicLifecycle.CastingInstalled && FairyNativeBindings.IsWing(Native) && autonomous) return null;
            if (!TrickAutonomyAllowed(Native, actor, target, autonomous)) return null;
            if (MagicLifecycle.CastingInstalled && FairyNativeBindings.IsWing(Native))
                return NativeWrapperPairs.WithCallbacks(WingImplementation(Native), target, actor, priority, autonomous, cancellable,
                    TuningFor(Native, target, actor, null), started, completed, failed);
            if (!Governs(Native, actor, target)) return WingImplementation(Native).CreateInstanceWithCallbacks(target, actor, priority, autonomous, cancellable, started, completed, failed);
            if (FairyNativeBindings.IsPairedSocial(Native))
            {
                InteractionInstanceParameters parameters = new InteractionInstanceParameters(
                    new TunedCallbackPair(Native, target, TuningFor(Native, target, actor, null), started, completed, failed),
                    actor, priority, autonomous, cancellable);
                return CreateInstanceFromParameters(ref parameters);
            }
            FairyAbilityCast.Definition cast = new FairyAbilityCast.Definition(Native);
            return NativeWrapperPairs.WithCallbacks(cast, target, actor, priority, autonomous, cancellable,
                TuningFor(Native, target, actor, null), started, completed, failed);
        }
        public void PopulatePieMenuPicker(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> tabs,
            out List<ObjectPicker.HeaderInfo> headers, out int selectable)
        { NativeWrapperPairs.PopulatePicker(Native, ref parameters, out tabs, out headers, out selectable); }
        public MenuItem.ObjectPickerTitleDelegate GetPickerTitleDelegate() { return Native == null ? null : Native.GetPickerTitleDelegate(); }
    }

    [Persistable]
    internal sealed class TrapFairyMenuDefinition : FairyMenuDefinition, Sims3.Gameplay.ActorSystems.IImaginaryFriendAllowedInteractionDefinition
    { internal TrapFairyMenuDefinition(InteractionDefinition native, bool grouped) : base(native, grouped) { } }

    [Persistable]
    internal sealed class SoloFairyMenuDefinition : FairyMenuDefinition, ISoloInteractionDefinition
    { internal SoloFairyMenuDefinition(InteractionDefinition native, bool grouped) : base(native, grouped) { } }

    [Persistable]
    internal sealed class FireFairyMenuDefinition : FairyMenuDefinition, IUsableDuringFire
    { internal FireFairyMenuDefinition(InteractionDefinition native, bool grouped) : base(native, grouped) { } }

    [Persistable]
    internal sealed class SoloFireFairyMenuDefinition : FairyMenuDefinition, ISoloInteractionDefinition, IUsableDuringFire
    { internal SoloFireFairyMenuDefinition(InteractionDefinition native, bool grouped) : base(native, grouped) { } }

    internal static class ManifestSeedRules
    {
        internal static bool Allowed(PlantRarity rarity)
        { return rarity == PlantRarity.Common || rarity == PlantRarity.Uncommon || rarity == PlantRarity.Rare; }

        internal static float Cost(PlantRarity rarity)
        { return rarity == PlantRarity.Common ? 15f : rarity == PlantRarity.Uncommon ? 27f : 50f; }
        internal static uint RarityColor(PlantRarity rarity)
        { return rarity == PlantRarity.Common ? 0xFF207A35u : rarity == PlantRarity.Uncommon ? 0xFF245FC4u : 0xFFC62828u; }
        private static bool Readable(string text)
        { return !String.IsNullOrEmpty(text) && text.Trim().Length > 0 && !text.StartsWith("Gameplay/", StringComparison.OrdinalIgnoreCase); }
        internal static string DisplayName(string seedName, string ingredientName, string plantName)
        {
            if (Readable(seedName)) return seedName.Trim();
            if (Readable(ingredientName)) return JournalText.Format("Arcana.Fairy.Seed.NameFallback", ingredientName.Trim());
            if (Readable(plantName)) return JournalText.Format("Arcana.Fairy.Seed.NameFallback", plantName.Trim());
            return JournalText.Get("Arcana.Fairy.Seed.GenericName");
        }
    }

    internal static class FairySeeds
    {
        internal static List<IngredientData> Candidates()
        {
            List<IngredientData> result = new List<IngredientData>();

            foreach (IngredientData data in IngredientData.GetAllSeedsUnlimited())
            {
                if (data == null || data.IsAbstract || data.IsMushrooms || !GameUtils.IsInstalled(data.RequiredDataVersion)) continue;
                PlantDefinition plant = PlantDefinition.GetPlantDefinition(data.PlantName);
                if (plant == null || plant.LimitedAvailability || !ManifestSeedRules.Allowed(plant.Rarity)) continue;
                result.Add(data);
            }
            return result;
        }
        internal static bool Available() { return Candidates().Count > 0; }
        internal static float Cost(IngredientData seed)
        {
            PlantDefinition plant = seed == null ? null : PlantDefinition.GetPlantDefinition(seed.PlantName);
            return ManifestSeedRules.Cost(plant == null ? PlantRarity.Rare : plant.Rarity);
        }
        internal static bool CreateOne(Sim actor, IngredientData selected)
        {
            if (selected == null || !Candidates().Contains(selected)) return false;
            Ingredient seed = Ingredient.Create(selected, Quality.VeryNice, true, PlayerDisclosure.Exposed);
            if (seed != null && !seed.IsSeed) { seed.Destroy(); return false; }
            return Store(actor, seed);
        }
        internal static bool Store(Sim actor, Ingredient seed)
        {
            if (seed == null) return false;
            bool kept = false;
            try
            {
                kept = actor != null && actor.Inventory != null && actor.Inventory.TryToAdd(seed);
                return kept;
            }
            finally { if (!kept) seed.Destroy(); }
        }
    }

    internal sealed class ManifestSeedChoice : IAbilityChoice, IAbilityChoiceMetadata, IAbilityChoiceOrder
    {
        private readonly Sim actor;
        internal readonly IngredientData Seed;
        private readonly PlantDefinition plant;
        internal ManifestSeedChoice(Sim actor, IngredientData data)
        { this.actor = actor; Seed = data; plant = PlantDefinition.GetPlantDefinition(data.PlantName); }
        public string Name { get { return ManifestSeedRules.DisplayName(plant.SeedName, Seed.Name, plant.Name); } }
        public string ColumnKey { get { return "Arcana.Fairy.Seed.Rarity"; } }
        public string Value { get { return PlantHelper.GetPlantRarityLocalizedString(plant.Rarity); } }
        public uint Color { get { return ManifestSeedRules.RarityColor(plant.Rarity); } }
        public int Order { get { return plant.Rarity == PlantRarity.Common ? 0 : plant.Rarity == PlantRarity.Uncommon ? 1 : 2; } }
        public string Body { get { return String.IsNullOrEmpty(plant.PlantDescription)
            ? JournalText.Format("Arcana.Fairy.Seed.Description", plant.Name) : plant.PlantDescription; } }
        public string Benefit
        {
            get
            {
                CostQuote quote; bool affordable = Quote(out quote);
                return JournalText.Format(affordable ? "Arcana.Fairy.Seed.Benefit" : "Arcana.Fairy.Seed.BenefitUnaffordable",
                    MagicCostRules.Number(quote.Upfront));
            }
        }
        private bool Quote(out CostQuote quote)
        {
            CastingRules rules = MagicCasters.ReadRules(actor);
            quote = FairyCosts.Execution(actor, rules, FairyAbilityCatalog.Find(ManifestSeed.PowerId).WithCost(FairySeeds.Cost(Seed)));
            return quote.Affordable(actor, rules);
        }
        public Sims3.UI.UIImage Icon
        {
            get
            {
                Sims3.UI.UIImage image = Sims3.UI.UIUtils.GetUIImageFromThumbnailKey(Seed.GetThumbnailKey(ThumbnailSize.Large));
                if (image == null) image = Sims3.UI.UIUtils.GetUIImageFromThumbnailKey(plant.GetThumbnailIcon());
                return image ?? Sims3.UI.UIManager.LoadUIImage(OccultActionIcons.For(actor));
            }
        }
        public string Description { get { return Body; } }
        public ResourceKey ImageKey { get { return ResourceKey.kInvalidResourceKey; } }
        public int Price { get { return 0; } }
        public bool HideIfDisabled { get { return false; } }
        public Sims3.UI.Hud.LifetimeRewardCategories LifetimeRewardCategory { get { return Sims3.UI.Hud.LifetimeRewardCategories.All; } }
        public bool IsSameAs(Sims3.UI.Hud.IUIRewardTrait other) { return Object.ReferenceEquals(this, other); }
        public bool IsTraitDisabled() { CostQuote quote; return !Quote(out quote); }
        public bool HasRequiredChip(out string name) { name = String.Empty; return false; }
        internal static IngredientData Choose(Sim actor)
        {
            List<IAbilityChoice> choices = new List<IAbilityChoice>();
            foreach (IngredientData data in FairySeeds.Candidates()) choices.Add(new ManifestSeedChoice(actor, data));
            ManifestSeedChoice selected = AbilityChoiceDialog.Show(choices, "Arcana.Fairy.Ability.manifest_seed.Name", "Arcana.Fairy.Seed.Column",
                "Arcana.Fairy.Seed.Accept", null) as ManifestSeedChoice;
            return selected == null ? null : selected.Seed;
        }
    }

    public sealed class ManifestSeed : Interaction<Sim, Sim>
    {
        internal const string PowerId = "manifest_seed";
        public static readonly InteractionDefinition Singleton = new Definition();
        [Persistable(false)] private FairyConjuration presentation;

        public override ThumbnailKey GetIconKey() { return OccultActionIcons.Thumbnail(Actor); }

        protected override bool Run()
        {
            CostQuote quote;
            if (Actor != Target || Interrupted || !FairyPowerGate.Ready(Actor, Target, PowerId, out quote)
                || Actor.Inventory == null || !FairySeeds.Available()) return false;
            bool entered = false, updating = false, committed = false;
            try
            {
                presentation = FairyConjuration.Acquire(Actor, FairyConjuration.SeedGraphFor(Actor));
                if (presentation == null) return false;
                mCurrentStateMachine = presentation.Graph;
                StandardEntry(); entered = true;
                BeginCommodityUpdates(); updating = true;
                presentation.Begin();
                IngredientData selected = ManifestSeedChoice.Choose(Actor);
                if (selected == null || Interrupted) return false;
                FairyAbility priced = FairyAbilityCatalog.Find(PowerId).WithCost(FairySeeds.Cost(selected));
                if (!FairyPowerGate.Ready(Actor, Target, priced, out quote)) return false;
                presentation.Finish();
                // Animations and the picker yield: recheck access and the chosen seed's
                // discounted price before creating it or spending power/dust.
                if (Interrupted || !FairyPowerGate.Ready(Actor, Target, priced, out quote)
                    || !FairySeeds.CreateOne(Actor, selected)) return false;
                FairyPowerGate.Commit(Actor, priced, quote);
                committed = true;
                return true;
            }
            finally
            {
                try
                {
                    try { if (updating) EndCommodityUpdates(committed); }
                    finally { if (entered) StandardExit(); }
                }
                finally { ReleasePresentation(); }
            }
        }
        private bool Interrupted
        { get { return Cancelled || Actor == null || Actor.HasBeenDestroyed || Actor.HasExitReason(ExitReason.Default); } }
        private void ReleasePresentation()
        { FairyConjuration.Release(ref presentation, ref mCurrentStateMachine); }
        public override void Cleanup()
        { try { ReleasePresentation(); } finally { base.Cleanup(); } }

        public sealed class Definition : InteractionDefinition<Sim, Sim, ManifestSeed>, IHasTraitIcon, IHasMenuPathIcon
        {
            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair) { return FairyPowerGate.Name(PowerId); }
            public override string[] GetPath(bool female) { return FairyVerbs.Root(); }
            public ResourceKey GetTraitIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }
            public ResourceKey GetPathIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }
            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                if (actor == null || actor != target || actor.IsSleeping || !actor.InWorld || actor.Inventory == null
                    || !FairyPowerGate.Test(actor, target, PowerId, autonomous, ref tooltip)) return false;
                if (FairySeeds.Available()) return true;
                tooltip = InteractionInstance.CreateTooltipCallback(JournalText.Get("Arcana.Fairy.Seed.Unavailable"));
                return false;
            }
        }
    }

    public sealed class Elfshot : Interaction<Sim, Sim>
    {
        internal const string PowerId = "elfshot";
        public static readonly InteractionDefinition Singleton = new Definition();
        [Persistable(false)] private FairyConjuration presentation;
        [Persistable(false)] private bool committed, released;
        public override ThumbnailKey GetIconKey() { return OccultActionIcons.Thumbnail(Actor); }
        private bool Interrupted { get { return Cancelled || Actor == null || Actor.HasBeenDestroyed
            || Target == null || Target.HasBeenDestroyed || Actor.HasExitReason(ExitReason.Default); } }
        protected override bool Run()
        {
            CostQuote quote;
            if (Interrupted || !ElfshotIllness.ValidTarget(Actor, Target)
                || !FairyPowerGate.Ready(Actor, Target, PowerId, out quote)
                || Target.BuffManager.HasElement(ElfshotIllness.Id) || !Actor.RouteToObjectRadius(Target, 2f)
                || !Actor.RouteTurnToFace(Target.Position)) return false;
            bool entered = false, updating = false;
            try
            {
                presentation = FairyConjuration.Acquire(Actor, Actor.SimDescription.TeenOrAbove
                    ? FairyConjuration.ElfshotGraph : FairyConjuration.DustGraph);
                if (presentation == null) return false;
                mCurrentStateMachine = presentation.Graph;
                presentation.Graph.AddOneShotScriptEventHandler(101u, OnRelease);
                presentation.Graph.AddOneShotScriptEventHandler(102u, OnImpact);
                StandardEntry(); entered = true;
                BeginCommodityUpdates(); updating = true;
                presentation.Play();

                if (!committed && !Interrupted) { OnRelease(null, null); Apply(); }
                return committed;
            }
            finally
            {
                try { try { if (updating) EndCommodityUpdates(committed); } finally { if (entered) StandardExit(); } }
                finally { Release(); }
            }
        }
        private void OnRelease(StateMachineClient sender, IEvent evt)
        {
            if (released || Interrupted) return;
            released = true;
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) return;
            VisualEffect fx = VisualEffect.Create(Target.SimDescription.TeenOrAbove
                ? "ep5UnicornBlessBlackSparklesToAdult" : "ep5UnicornBlessBlackSparklesToChild");
            if (fx == null) return;
            try
            {
                if (!fx.ParentTo(Actor, Sim.FXJoints.RightHand)) return;
                fx.SetTargetObjectAndSlotOrBone(Target, Sim.FXJoints.Head, false);
                if (!fx.Start(VisualEffect.TransitionType.SoftTransition, false)) return;
                fx.SetAutoDestroy(true);
                fx = null;
            }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Elfshot release effect", error); }
            finally { if (fx != null) fx.Dispose(); }
        }
        private void OnImpact(StateMachineClient sender, IEvent evt) { Apply(); }
        private void Apply()
        {
            CostQuote quote;
            if (committed || Interrupted || !ElfshotIllness.ValidTarget(Actor, Target)
                || Target.BuffManager.HasElement(ElfshotIllness.Id)
                || !FairyPowerGate.Ready(Actor, Target, PowerId, out quote)) return;
            if (EnchantmentEffects.Resists(Actor, Target, this) || !FairyMoodlets.Give(Target, ElfshotIllness.Id, ElfshotIllness.Hours * 60f)) return;
            committed = true;
            FairyPowerGate.Commit(Actor, PowerId, quote);
            VisualEffect fx = VisualEffect.Create("ep7WandSpellPestilenceHit_main");
            if (fx != null)
            {
                try
                {
                    if (fx.ParentTo(Target, Sim.FXJoints.Pelvis) && fx.Start(VisualEffect.TransitionType.SoftTransition, false))
                    { fx.SetAutoDestroy(true); fx = null; }
                }
                catch (ResetException) { throw; }
                catch (Exception error) { JournalBootstrap.ReportOnce("Elfshot impact effect", error); }
                finally { if (fx != null) fx.Dispose(); }
            }
            Target.PlayReaction(ReactionTypes.HeadPain, ReactionSpeed.Immediate);
        }
        private void Release()
        { FairyConjuration.Release(ref presentation, ref mCurrentStateMachine); }
        public override void Cleanup() { try { Release(); } finally { base.Cleanup(); } }
        public sealed class Definition : InteractionDefinition<Sim, Sim, Elfshot>, IHasTraitIcon, IHasMenuPathIcon
        {
            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair) { return FairyPowerGate.Name(PowerId); }
            public override string[] GetPath(bool female) { return FairyVerbs.Root(); }
            public ResourceKey GetTraitIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }
            public ResourceKey GetPathIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }
            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                if (actor == null || actor.IsSleeping || !actor.InWorld || !ElfshotIllness.ValidTarget(actor, target)
                    || !FairyPowerGate.Test(actor, target, PowerId, autonomous, ref tooltip)) return false;
                if (!target.BuffManager.HasElement(ElfshotIllness.Id)) return true;
                tooltip = InteractionInstance.CreateTooltipCallback(JournalText.Get("Arcana.Fairy.Elfshot.AlreadyAffected"));
                return false;
            }
        }
    }

    public sealed class EnchantedGrove : Interaction<Sim, Sim>
    {
        public override Sims3.SimIFace.ThumbnailKey GetIconKey() { return OccultActionIcons.Thumbnail(Actor); }

        internal const string PowerId = "enchanted_grove";
        internal const string EndsKey = "grove.ends";
        internal const float StayHours = 5f;
        private static readonly CommodityKind[] Restored = { CommodityKind.Energy, CommodityKind.Hygiene };
        private static readonly float[] Gain = { 21.33f, 15f };
        private static readonly CommodityKind[] Slowed = { CommodityKind.Hunger, CommodityKind.Bladder };
        public static readonly InteractionDefinition Singleton = new Definition();
        [Persistable(false)] private static readonly List<EnchantedGrove> Active = new List<EnchantedGrove>();

        [Persistable(false)] private bool hidden;
        [Persistable(false)] private bool resting;
        [Persistable(false)] private bool leavingWorld;
        [Persistable(false)] private bool resumeQueued;
        [Persistable(false)] private readonly List<MotiveDelta> recovery = new List<MotiveDelta>();

        internal static bool IsResting(Sim sim)
        {
            EnchantedGrove grove = sim == null ? null : sim.CurrentInteraction as EnchantedGrove;
            return grove != null && grove.resting;
        }

        internal static void Resume(Sim sim)
        {
            if (sim == null || sim.HasBeenDestroyed || sim.SimDescription == null || !sim.InWorld) return;
            SpellKnowledgeSkill state = FairyPower.Read(sim.SimDescription, false);
            if (state == null || state.Timer(EndsKey) == 0 || IsRunning(sim) || sim.InteractionQueue == null) return;

            if (sim.CurrentInteraction is EnchantedGrove || sim.InteractionQueue.HasInteractionOfType(Singleton)) return;
            if (state.Timer(EndsKey) > SimClock.CurrentTicks)
            {
                EnchantedGrove resume = Singleton.CreateInstance(sim, sim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as EnchantedGrove;
                if (resume != null)
                {
                    resume.resumeQueued = true;
                    if (sim.InteractionQueue.AddNext(resume))
                    {
                        if (!Active.Contains(resume)) Active.Add(resume);
                        return;
                    }
                    resume.resumeQueued = false;
                }
            }
            state.SetTimer(EndsKey, 0);
            Show(sim);
        }

        internal static void ForgetAll()
        {
            foreach (EnchantedGrove grove in Active)
            {
                grove.leavingWorld = true;
                grove.resting = false;
            }
            Active.Clear();
        }

        private static bool IsRunning(Sim sim)
        {
            foreach (EnchantedGrove grove in Active) if (grove.Actor == sim) return true;
            return false;
        }

        protected override bool Run()
        {
            if (leavingWorld) return false;
            SpellKnowledgeSkill state = FairyPower.Read(Actor.SimDescription, true);
            if (state == null) return false;
            long now = SimClock.CurrentTicks;
            long ends = state.Timer(EndsKey);
            if (ends != 0 && ends <= now)
            {
                state.SetTimer(EndsKey, 0);
                resumeQueued = false;
                Show(Actor);
                return false;
            }
            bool resume = ends > now;
            CostQuote quote;
            if (!resume && !FairyPowerGate.Ready(Actor, Target, PowerId, out quote)) return false;
            StandardEntry(false);
            try
            {
                for (int index = 0; index < Restored.Length; index++)
                    if (Actor.Motives.HasMotive(Restored[index])) recovery.Add(AddMotiveDelta(Restored[index], Gain[index]));
                if (!resume) state.SetTimer(EndsKey, now + SimClock.ConvertToTicks(StayHours, TimeUnit.Hours));
                if (!Active.Contains(this)) Active.Add(this);
                hidden = true;
                if (!resume) Actor.FadeOut(true, false);
                Actor.SetHiddenFlags(Actor.GetHiddenFlags() | HiddenFlags.Model);
                resting = true;
                float[] last = new float[Slowed.Length];
                for (int i = 0; i < Slowed.Length; i++) last[i] = Actor.Motives.HasMotive(Slowed[i]) ? Actor.Motives.GetValue(Slowed[i]) : 0f;
                JournalBootstrap.RefreshMeter();
                while (resting && Actor.IsSelectable && !Actor.HasBeenDestroyed && Actor.InWorld && !Actor.HasExitReason(ExitReason.Default)
                    && SimClock.CurrentTicks < state.Timer(EndsKey))
                {
                    Simulator.Sleep(30);
                    if (!resting) break;
                    for (int i = 0; i < Slowed.Length; i++)
                    {
                        if (!Actor.Motives.HasMotive(Slowed[i])) continue;
                        float value = Actor.Motives.GetValue(Slowed[i]);
                        if (value < last[i]) Actor.Motives.ChangeValue(Slowed[i], (last[i] - value) * 0.5f);
                        last[i] = Actor.Motives.GetValue(Slowed[i]);
                    }
                }
                return true;
            }
            finally
            {
                Release();
                StandardExit(false, false);
            }
        }

        public override void Cleanup()
        {
            try { Release(); }
            finally { base.Cleanup(); }
        }

        private void Release()
        {
            resting = false;
            Active.Remove(this);
            while (recovery.Count > 0)
            {
                int last = recovery.Count - 1;
                MotiveDelta delta = recovery[last];
                recovery.RemoveAt(last);
                RemoveMotiveDelta(delta);
            }
            if (!hidden && !resumeQueued) return;
            hidden = false;
            resumeQueued = false;
            if (leavingWorld || Actor == null || Actor.HasBeenDestroyed) return;
            SpellKnowledgeSkill state = FairyPower.Read(Actor.SimDescription, false);
            if (state != null) state.SetTimer(EndsKey, 0);
            Show(Actor);
            JournalBootstrap.RefreshMeter();
        }

        private static void Show(Sim sim)
        {
            if (sim == null || sim.HasBeenDestroyed) return;
            sim.SetHiddenFlags(sim.GetHiddenFlags() & ~HiddenFlags.Model);
            sim.FadeIn(false, GameObject.kGlobalObjectFadeTime);
        }

        public sealed class Definition : InteractionDefinition<Sim, Sim, EnchantedGrove>, Sims3.Gameplay.Interactions.IHasTraitIcon, Sims3.Gameplay.Interactions.IHasMenuPathIcon
        {
            public Sims3.SimIFace.ResourceKey GetTraitIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }
            public Sims3.SimIFace.ResourceKey GetPathIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }

            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair) { return FairyPowerGate.Name(PowerId); }
            public override string[] GetPath(bool female) { return FairyVerbs.Root(); }
            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                if (actor != target || !actor.IsSelectable || actor.IsSleeping || !actor.InWorld) return false;
                SpellKnowledgeSkill state = FairyPower.Read(actor.SimDescription, false);
                if (state != null && state.Timer(EndsKey) > SimClock.CurrentTicks) return !autonomous;
                return FairyPowerGate.Test(actor, target, PowerId, autonomous, ref tooltip);
            }
        }
    }

    internal static class FairyVerbs
    {
        internal static string[] Root() { return new[] { JournalText.Get("Arcana.Fairy.Menu") }; }

        internal static void Install(Sim sim)
        {
            if (sim == null || sim.HasBeenDestroyed) return;
            sim.AddInteraction(CreateFairyDust.Singleton, true);
            sim.AddInteraction(ManifestSeed.Singleton, true);
            sim.AddInteraction(Elfshot.Singleton, true);
            sim.AddInteraction(AbsorbEmotion.Singleton, true);
            sim.AddInteraction(BottleEmotion.Singleton, true);
            sim.AddInteraction(DrinkBottledEmotion.Singleton, true);
            sim.AddInteraction(ProjectEmotion.Singleton, true);
            sim.AddInteraction(EnchantedGrove.Singleton, true);
            foreach (InteractionDefinition definition in InfluenceRelationship.Singletons) sim.AddInteraction(definition, true);
            foreach (InteractionDefinition definition in TwistFortune.Singletons) sim.AddInteraction(definition, true);
            foreach (InteractionDefinition definition in LastingFeelings.Singletons) sim.AddInteraction(definition, true);
            sim.AddInteraction(ReleaseLastingFeelings.Singleton, true);
            EnchantedGrove.Resume(sim);
        }
    }

    public sealed class CreateFairyDust : Interaction<Sim, Sim>
    {
        public override Sims3.SimIFace.ThumbnailKey GetIconKey() { return OccultActionIcons.Thumbnail(Actor); }

        internal const string PowerId = "create_fairy_dust";
        public static readonly InteractionDefinition Singleton = new Definition();
        [Persistable(false)] private FairyConjuration presentation;

        protected override bool Run()
        {
            CostQuote quote;
            if (Actor != Target || Interrupted || !FairyPowerGate.Ready(Actor, Target, PowerId, out quote)
                || FairyDustSupply.Count(Actor) >= FairyDustSupply.MostCarried) return false;

            bool entered = false;
            bool updating = false;
            bool committed = false;
            try
            {
                presentation = FairyConjuration.Acquire(Actor);
                if (presentation == null) return false;
                mCurrentStateMachine = presentation.Graph;
                StandardEntry();
                entered = true;
                BeginCommodityUpdates();
                updating = true;
                presentation.Play();

                // Recheck after the yielding animation; neither a canceled cast nor a failed inventory insertion costs power.
                if (Interrupted || !FairyPowerGate.Ready(Actor, Target, PowerId, out quote)
                    || FairyDustSupply.Count(Actor) >= FairyDustSupply.MostCarried) return false;
                if (!FairyDustSupply.CreateOne(Actor)) return false;
                FairyPowerGate.Commit(Actor, PowerId, quote);
                committed = true;
                return true;
            }
            finally
            {
                try
                {
                    try { if (updating) EndCommodityUpdates(committed); }
                    finally { if (entered) StandardExit(); }
                }
                finally { ReleasePresentation(); }
            }
        }

        private bool Interrupted
        {
            get { return Cancelled || Actor == null || Actor.HasBeenDestroyed || Actor.HasExitReason(ExitReason.Default); }
        }

        private void ReleasePresentation()
        { FairyConjuration.Release(ref presentation, ref mCurrentStateMachine); }

        public override void Cleanup()
        {
            try { ReleasePresentation(); }
            finally { base.Cleanup(); }
        }

        public sealed class Definition : InteractionDefinition<Sim, Sim, CreateFairyDust>, IHasTraitIcon, IHasMenuPathIcon
        {
            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair) { return FairyPowerGate.Name(PowerId); }
            public override string[] GetPath(bool female) { return FairyVerbs.Root(); }
            public ResourceKey GetTraitIcon(Sim sim, GameObject target)
            { return OccultActionIcons.For(sim); }
            public ResourceKey GetPathIcon(Sim sim, GameObject target) { return GetTraitIcon(sim, target); }

            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                if (actor == null || actor != target || actor.IsSleeping || !actor.InWorld || !FairyPowerGate.Test(actor, target, PowerId, autonomous, ref tooltip)) return false;
                if (FairyDustSupply.Count(actor) < FairyDustSupply.MostCarried) return true;
                tooltip = InteractionInstance.CreateTooltipCallback(JournalText.Get("Arcana.Fairy.Dust.Full"));
                return false;
            }
        }
    }

    public sealed class AbsorbEmotion : Interaction<Sim, Sim>
    {
        public override Sims3.SimIFace.ThumbnailKey GetIconKey() { return OccultActionIcons.Thumbnail(Actor); }

        internal const string PowerId = "absorb_emotion";
        internal const float TargetHours = 6f;
        internal const float BonusHours = 12f;
        public static readonly InteractionDefinition Singleton = new Definition();

        internal static string AbsorbTargetKey(Sim target)
        { return "absorb.target." + target.SimDescription.SimDescriptionId.ToString(CultureInfo.InvariantCulture); }

        internal static void AbsorbStrength(float effect, out float fraction, out float bonus)
        {
            if (effect <= 0f || float.IsNaN(effect) || float.IsInfinity(effect)) { fraction = 0f; bonus = 0f; return; }
            fraction = effect >= 75f ? 0.35f : effect >= 25f ? 0.25f : 0.15f;
            bonus = effect >= 75f ? 0.25f : effect >= 25f ? 0.15f : 0.05f;
        }

        protected override bool Run()
        {
            CostQuote quote;
            if (Actor == null || Actor.HasBeenDestroyed || Actor.IsSleeping || !Actor.InWorld || !FairyPowerGate.Human(Target)
                || !FairyPowerGate.Ready(Actor, Target, PowerId, out quote)) return false;
            SpellKnowledgeSkill state = FairyPower.Read(Actor.SimDescription, true);
            long now = SimClock.CurrentTicks;
            if (state == null || state.Timer(AbsorbTargetKey(Target)) > now) return false;
            AbsorbMoodletChoice choice = AbsorbEmotionDialog.Show(Actor, Target);
            if (choice == null || !FairyPowerGate.Ready(Actor, Target, PowerId, out quote)) return false;
            if (Actor != Target && !Actor.RouteToObjectRadius(Target, 1.5f)) return false;
            bool entered = false, updating = false, committed = false;
            try
            {
                StandardEntry(); entered = true;
                BeginCommodityUpdates(); updating = true;
                // Same graph and state as the native Fairy Project Aura gesture,
                // without invoking its buff, skill or ongoing-aura effects.
                EnterStateMachine("Aura", "Enter", "x");
                AnimateSim("Aura");
                now = SimClock.CurrentTicks;
                if (Cancelled || Actor == null || Actor.HasBeenDestroyed || Actor.HasExitReason(ExitReason.Default) || !FairyPowerGate.Human(Target)
                    || !FairyPowerGate.Ready(Actor, Target, PowerId, out quote)) return false;
                if (state.Timer(AbsorbTargetKey(Target)) > now || !MoodletAbsorption.Consume(Target, choice.Buff, choice.SourceValue)) return false;
                float bonus = choice.Bonus;
                CastingRules rules = MagicCasters.ReadRules(Actor);
                FairyPower.Change(Actor, rules, choice.RestoreFraction * rules.Capacity, false);
                long ends = now + SimClock.ConvertToTicks(BonusHours, TimeUnit.Hours);
                float held = state.Timer(FairyPower.AbsorbEndsKey) > now ? state.Value(FairyPower.AbsorbBonusKey) : 0f;
                if (bonus >= held)
                {
                    state.SetValue(FairyPower.AbsorbBonusKey, bonus);
                    state.SetTimer(FairyPower.AbsorbEndsKey, ends);
                }
                state.SetTimer(AbsorbTargetKey(Target), now + SimClock.ConvertToTicks(TargetHours, TimeUnit.Hours));
                FairyPowerGate.Commit(Actor, PowerId, quote);
                committed = true;
                return true;
            }
            finally
            {
                try
                {
                    try { if (updating) EndCommodityUpdates(committed); }
                    finally { if (entered) StandardExit(); }
                }
                finally
                {
                    StateMachineClient graph = mCurrentStateMachine; mCurrentStateMachine = null;
                    if (graph != null) graph.Dispose();
                }
            }
        }

        public sealed class Definition : InteractionDefinition<Sim, Sim, AbsorbEmotion>, Sims3.Gameplay.Interactions.IHasTraitIcon, Sims3.Gameplay.Interactions.IHasMenuPathIcon
        {
            public Sims3.SimIFace.ResourceKey GetTraitIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }
            public Sims3.SimIFace.ResourceKey GetPathIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }

            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair) { return FairyPowerGate.Name(PowerId); }
            public override string[] GetPath(bool female) { return FairyVerbs.Root(); }
            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                if (autonomous || !FairyPower.IsFairy(actor) || actor.IsSleeping || !actor.InWorld || !FairyPowerGate.Human(target)) return false;
                if (!FairyAbilityRules.Unlocked(actor, FairyAbilityCatalog.Find(PowerId)))
                {
                    tooltip = null;
                    return false;
                }
                if (!FairyPowerGate.Test(actor, target, PowerId, autonomous, ref tooltip)) return false;
                if (target.BuffManager == null || !AbsorbEmotionDialog.HasMoodlets(target))
                {
                    tooltip = InteractionInstance.CreateTooltipCallback(JournalText.Get("Arcana.Fairy.Absorb.Empty"));
                    return false;
                }
                SpellKnowledgeSkill state = FairyPower.Read(actor.SimDescription, false);
                if (state == null || state.Timer(AbsorbTargetKey(target)) <= SimClock.CurrentTicks) return true;
                tooltip = InteractionInstance.CreateTooltipCallback(JournalText.Get("Arcana.Fairy.Cast.Cooldown"));
                return false;
            }
        }
    }

    public sealed class BottleEmotion : ImmediateInteraction<Sim, Sim>
    {
        public override Sims3.SimIFace.ThumbnailKey GetIconKey() { return OccultActionIcons.Thumbnail(Actor); }

        internal const string PowerId = "bottle_emotion";
        internal const int MostBottles = 5;
        internal const float Restores = 25f;
        public static readonly InteractionDefinition Singleton = new Definition();

        protected override bool Run()
        {
            CostQuote quote;
            SpellKnowledgeSkill state = FairyPower.Read(Actor.SimDescription, true);
            if (state == null || state.FairyBottles.Count >= MostBottles || !FairyPowerGate.Ready(Actor, Target, PowerId, out quote)) return false;
            state.FairyBottles.Add(FairyPowerGate.EmotionOf(Actor) < 0 ? "BottledGloom" : "BottledDelight");
            FairyPowerGate.Commit(Actor, PowerId, quote);
            return true;
        }

        public sealed class Definition : ImmediateInteractionDefinition<Sim, Sim, BottleEmotion>, Sims3.Gameplay.Interactions.IHasTraitIcon, Sims3.Gameplay.Interactions.IHasMenuPathIcon
        {
            public Sims3.SimIFace.ResourceKey GetTraitIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }
            public Sims3.SimIFace.ResourceKey GetPathIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }

            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair) { return FairyPowerGate.Name(PowerId); }
            public override string[] GetPath(bool female) { return FairyVerbs.Root(); }
            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                if (actor != target || !FairyPowerGate.Test(actor, target, PowerId, autonomous, ref tooltip)) return false;
                SpellKnowledgeSkill state = FairyPower.Read(actor.SimDescription, false);
                if (state == null || state.FairyBottles.Count < MostBottles) return true;
                tooltip = InteractionInstance.CreateTooltipCallback(JournalText.Get("Arcana.Fairy.Bottle.Full"));
                return false;
            }
        }
    }

    public sealed class DrinkBottledEmotion : ImmediateInteraction<Sim, Sim>
    {
        public override Sims3.SimIFace.ThumbnailKey GetIconKey() { return OccultActionIcons.Thumbnail(Actor); }

        public static readonly InteractionDefinition Singleton = new Definition();

        protected override bool Run()
        {
            SpellKnowledgeSkill state = FairyPower.Read(Actor.SimDescription, false);
            if (state == null || state.FairyBottles.Count == 0) return false;
            string moodlet = state.FairyBottles[0];
            state.FairyBottles.RemoveAt(0);
            FairyPower.Change(Actor, MagicCasters.ReadRules(Actor), BottleEmotion.Restores, false);
            FairyMoodlets.Give(Actor, moodlet, 1f);
            return true;
        }

        public sealed class Definition : ImmediateInteractionDefinition<Sim, Sim, DrinkBottledEmotion>, Sims3.Gameplay.Interactions.IHasTraitIcon, Sims3.Gameplay.Interactions.IHasMenuPathIcon
        {
            public Sims3.SimIFace.ResourceKey GetTraitIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }
            public Sims3.SimIFace.ResourceKey GetPathIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }

            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair)
            {
                SpellKnowledgeSkill state = actor == null ? null : FairyPower.Read(actor.SimDescription, false);
                return JournalText.Format("Arcana.Fairy.Bottle.Drink", state == null ? 0 : state.FairyBottles.Count);
            }
            public override string[] GetPath(bool female) { return FairyVerbs.Root(); }
            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                if (autonomous || actor != target || !FairyPower.IsFairy(actor) || !MagicLifecycle.CastingInstalled) return false;
                SpellKnowledgeSkill state = FairyPower.Read(actor.SimDescription, false);
                return state != null && state.FairyBottles.Count > 0;
            }
        }
    }

    public sealed class ProjectEmotion : ImmediateInteraction<Sim, Sim>
    {
        public override Sims3.SimIFace.ThumbnailKey GetIconKey() { return OccultActionIcons.Thumbnail(Actor); }

        internal const string PowerId = "project_emotion";
        internal const float RoomHours = 24f;
        public static readonly InteractionDefinition Singleton = new Definition();

        protected override bool Run()
        {
            CostQuote quote;
            if (!FairyPowerGate.Ready(Actor, Target, PowerId, out quote)) return false;
            CastingRules rules = MagicCasters.ReadRules(Actor);
            int emotion = FairyPowerGate.EmotionOf(Actor);
            if (emotion == 0) return false;
            string name = emotion > 0 ? "ProjectedDelight" : "ProjectedGloom";
            float strength = rules.Fairy.Catching ? 2f : 1f;
            List<Sim> reached = new List<Sim>();
            reached.Add(Target);
            if (rules.Fairy.Catching && Target.LotCurrent != null)
                foreach (Sim sim in Target.LotCurrent.GetSims())
                    if (sim != Actor && sim != Target && sim.RoomId == Target.RoomId && FairyPowerGate.Human(sim)) reached.Add(sim);
            bool any = false;
            foreach (Sim sim in reached)
            {
                if (!FairyMoodlets.Give(sim, name, strength)) continue;
                any = true;
                if (rules.Fairy.Catching)
                {
                    BuffInstance given = sim.BuffManager.GetElement(FairyMoodlets.Id(name));
                    if (given != null) given.TimeoutCount = RoomHours * 60f;
                }
            }
            if (any) FairyPowerGate.Commit(Actor, PowerId, quote);
            return any;
        }

        public sealed class Definition : ImmediateInteractionDefinition<Sim, Sim, ProjectEmotion>, Sims3.Gameplay.Interactions.IHasTraitIcon, Sims3.Gameplay.Interactions.IHasMenuPathIcon
        {
            public Sims3.SimIFace.ResourceKey GetTraitIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }
            public Sims3.SimIFace.ResourceKey GetPathIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }

            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair) { return FairyPowerGate.Name(PowerId); }
            public override string[] GetPath(bool female) { return FairyVerbs.Root(); }
            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                if (actor == target || !FairyPowerGate.Human(target) || !FairyPowerGate.Test(actor, target, PowerId, autonomous, ref tooltip)) return false;
                if (FairyPowerGate.EmotionOf(actor) != 0) return true;
                tooltip = InteractionInstance.CreateTooltipCallback(JournalText.Get("Arcana.Fairy.Project.Neutral"));
                return false;
            }
        }
    }

    public sealed class InfluenceRelationship : ImmediateInteraction<Sim, Sim>
    {
        public override Sims3.SimIFace.ThumbnailKey GetIconKey() { return OccultActionIcons.Thumbnail(Actor); }

        internal const string PowerId = "influence_relationship";
        internal const float Shift = 15f;
        internal static readonly InteractionDefinition[] Singletons = { new Definition(true), new Definition(false) };

        protected override bool Run()
        {
            Definition definition = InteractionDefinition as Definition;
            CostQuote quote;
            if (definition == null || !FairyPowerGate.Ready(Actor, Target, PowerId, out quote)) return false;
            Relationship relationship = Relationship.Get(Actor, Target, true);
            if (relationship == null || relationship.LTR == null) return false;
            relationship.LTR.UpdateLiking(definition.Warm ? Shift : -Shift);
            FairyPowerGate.Commit(Actor, PowerId, quote);
            return true;
        }

        public sealed class Definition : ImmediateInteractionDefinition<Sim, Sim, InfluenceRelationship>, Sims3.Gameplay.Interactions.IHasTraitIcon, Sims3.Gameplay.Interactions.IHasMenuPathIcon
        {
            public Sims3.SimIFace.ResourceKey GetTraitIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }
            public Sims3.SimIFace.ResourceKey GetPathIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }

            internal readonly bool Warm;
            internal Definition(bool warm) { Warm = warm; }
            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair)
            { return JournalText.Get(Warm ? "Arcana.Fairy.Influence.Warm" : "Arcana.Fairy.Influence.Cool"); }
            public override string[] GetPath(bool female) { return new[] { JournalText.Get("Arcana.Fairy.Menu"), FairyPowerGate.Name(PowerId) }; }
            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                return actor != target && FairyPowerGate.Human(target) && FairyPowerGate.Test(actor, target, PowerId, autonomous, ref tooltip);
            }
        }
    }

    public sealed class TwistFortune : ImmediateInteraction<Sim, Sim>
    {
        public override Sims3.SimIFace.ThumbnailKey GetIconKey() { return OccultActionIcons.Thumbnail(Actor); }

        internal const string PowerId = "twist_fortune";
        internal const float LuckHours = 24f;
        internal static readonly InteractionDefinition[] Singletons = { new Definition(true), new Definition(false) };

        protected override bool Run()
        {
            Definition definition = InteractionDefinition as Definition;
            CostQuote quote;
            if (definition == null || !FairyPowerGate.Ready(Actor, Target, PowerId, out quote)) return false;
            BuffNames luck = definition.Good ? BuffNames.FeelingLucky : BuffNames.FeelingUnlucky;
            BuffInstance template;
            if (!BuffManager.BuffDictionary.TryGetValue((ulong)luck, out template)) return false;
            Target.BuffManager.RemoveElement(definition.Good ? BuffNames.FeelingUnlucky : BuffNames.FeelingLucky);
            Target.BuffManager.RemoveElement(luck);
            if (!Target.BuffManager.AddElementIgnoreDelay(luck, template.EffectValue, LuckHours * 60f, Origin.FromFairy)) return false;
            FairyPowerGate.Commit(Actor, PowerId, quote);
            return true;
        }

        public sealed class Definition : ImmediateInteractionDefinition<Sim, Sim, TwistFortune>, Sims3.Gameplay.Interactions.IHasTraitIcon, Sims3.Gameplay.Interactions.IHasMenuPathIcon
        {
            public Sims3.SimIFace.ResourceKey GetTraitIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }
            public Sims3.SimIFace.ResourceKey GetPathIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }

            internal readonly bool Good;
            internal Definition(bool good) { Good = good; }
            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair)
            { return JournalText.Get(Good ? "Arcana.Fairy.Fortune.Good" : "Arcana.Fairy.Fortune.Bad"); }
            public override string[] GetPath(bool female) { return new[] { JournalText.Get("Arcana.Fairy.Menu"), FairyPowerGate.Name(PowerId) }; }
            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                return FairyPowerGate.Human(target) && FairyPowerGate.Test(actor, target, PowerId, autonomous, ref tooltip);
            }
        }
    }

    public sealed class LastingFeelings : ImmediateInteraction<Sim, Sim>
    {
        public override Sims3.SimIFace.ThumbnailKey GetIconKey() { return OccultActionIcons.Thumbnail(Actor); }

        internal const string PowerId = "lasting_feelings";
        internal static readonly InteractionDefinition[] Singletons = { new Definition(true), new Definition(false) };

        internal static string BondKey(Sim target, bool joy)
        { return target.SimDescription.SimDescriptionId.ToString(CultureInfo.InvariantCulture) + ":" + (joy ? "LastingJoy" : "LastingSorrow"); }

        internal static string FindBond(SpellKnowledgeSkill state, Sim target)
        {
            if (state == null || target == null || target.SimDescription == null) return null;
            string prefix = target.SimDescription.SimDescriptionId.ToString(CultureInfo.InvariantCulture) + ":";
            foreach (string bond in state.FairyBonds) if (bond.StartsWith(prefix, StringComparison.Ordinal)) return bond;
            return null;
        }

        protected override bool Run()
        {
            Definition definition = InteractionDefinition as Definition;
            CostQuote quote;
            SpellKnowledgeSkill state = FairyPower.Read(Actor.SimDescription, true);
            if (definition == null || state == null || FindBond(state, Target) != null || !FairyPowerGate.Ready(Actor, Target, PowerId, out quote)) return false;
            string bond = BondKey(Target, definition.Joy);
            if (!FairyMoodlets.Give(Target, bond.Substring(bond.IndexOf(':') + 1), 1f)) return false;
            state.FairyBonds.Add(bond);
            FairyPowerGate.Commit(Actor, PowerId, quote);
            return true;
        }

        internal static void MaintainBonds(Sim fairy)
        {
            SpellKnowledgeSkill state = fairy == null ? null : FairyPower.Read(fairy.SimDescription, false);
            if (state == null || state.FairyBonds.Count == 0) return;
            foreach (string bond in state.FairyBonds.ToArray())
            {
                int split = bond.IndexOf(':');
                ulong id;
                if (split <= 0 || !ulong.TryParse(bond.Substring(0, split), NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) { state.FairyBonds.Remove(bond); continue; }
                SimDescription target = SimDescription.Find(id);
                if (target == null || target.IsDead) { state.FairyBonds.Remove(bond); continue; }
                Sim live = target.CreatedSim;
                OccultMoodlet moodlet = FairyMoodlets.Find(bond.Substring(split + 1));
                if (live != null && live.BuffManager != null && moodlet != null && !live.BuffManager.HasElement(moodlet.Id))
                    FairyMoodlets.Give(live, moodlet.Name, 1f);
            }
        }

        public sealed class Definition : ImmediateInteractionDefinition<Sim, Sim, LastingFeelings>, Sims3.Gameplay.Interactions.IHasTraitIcon, Sims3.Gameplay.Interactions.IHasMenuPathIcon
        {
            public Sims3.SimIFace.ResourceKey GetTraitIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }
            public Sims3.SimIFace.ResourceKey GetPathIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }

            internal readonly bool Joy;
            internal Definition(bool joy) { Joy = joy; }
            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair)
            { return JournalText.Get(Joy ? "Arcana.Fairy.Moodlet.LastingJoy.Name" : "Arcana.Fairy.Moodlet.LastingSorrow.Name"); }
            public override string[] GetPath(bool female) { return new[] { JournalText.Get("Arcana.Fairy.Menu"), FairyPowerGate.Name(PowerId) }; }
            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                if (actor == target || !FairyPowerGate.Human(target) || !FairyPowerGate.Test(actor, target, PowerId, autonomous, ref tooltip)) return false;
                return FindBond(FairyPower.Read(actor.SimDescription, false), target) == null;
            }
        }
    }

    public sealed class ReleaseLastingFeelings : ImmediateInteraction<Sim, Sim>
    {
        public override Sims3.SimIFace.ThumbnailKey GetIconKey() { return OccultActionIcons.Thumbnail(Actor); }

        public static readonly InteractionDefinition Singleton = new Definition();

        protected override bool Run()
        {
            SpellKnowledgeSkill state = FairyPower.Read(Actor.SimDescription, false);
            string bond = LastingFeelings.FindBond(state, Target);
            if (bond == null) return false;
            state.FairyBonds.Remove(bond);
            OccultMoodlet moodlet = FairyMoodlets.Find(bond.Substring(bond.IndexOf(':') + 1));
            if (moodlet != null && Target.BuffManager != null) Target.BuffManager.RemoveElement(moodlet.Id);
            return true;
        }

        public sealed class Definition : ImmediateInteractionDefinition<Sim, Sim, ReleaseLastingFeelings>, Sims3.Gameplay.Interactions.IHasTraitIcon, Sims3.Gameplay.Interactions.IHasMenuPathIcon
        {
            public Sims3.SimIFace.ResourceKey GetTraitIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }
            public Sims3.SimIFace.ResourceKey GetPathIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }

            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair) { return JournalText.Get("Arcana.Fairy.Bond.Release"); }
            public override string[] GetPath(bool female) { return FairyVerbs.Root(); }
            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                return !autonomous && FairyPower.IsFairy(actor) && LastingFeelings.FindBond(FairyPower.Read(actor.SimDescription, false), target) != null;
            }
        }
    }

    internal sealed class AbsorbMoodletChoice : IAbilityChoice
    {
        private readonly Sim actor;
        internal readonly BuffInstance Buff;
        internal readonly float SourceValue;
        internal readonly float RestoreFraction, Bonus;
        internal readonly string MoodletName, MoodletDescription;
        internal AbsorbMoodletChoice(Sim actor, Sim owner, BuffInstance buff)
        {
            this.actor = actor; Buff = buff; SourceValue = buff.EffectValue;
            MoodletName = MoodletText.Name(owner, buff);
            MoodletDescription = MoodletText.Description(owner, buff);
            AbsorbEmotion.AbsorbStrength(buff.EffectValue, out RestoreFraction, out Bonus);
        }
        public string Body { get { return MoodletDescription; } }
        public UIImage Icon { get { return UIManager.LoadUIImage(ImageKey); } }
        public string Name { get { return MoodletName; } }
        public string Description { get { return MoodletDescription + "\n\n" + Benefit; } }
        public ResourceKey ImageKey { get { return Buff.ThumbKey; } }
        public bool HideIfDisabled { get { return false; } }
        public int Price { get { return (int)PowerGain; } }
        public LifetimeRewardCategories LifetimeRewardCategory { get { return LifetimeRewardCategories.All; } }
        public bool IsSameAs(IUIRewardTrait other) { return Object.ReferenceEquals(this, other); }
        public bool IsTraitDisabled() { return false; }
        public bool HasRequiredChip(out string name) { name = String.Empty; return false; }
        private float PowerGain
        {
            get
            {
                CastingRules rules = MagicCasters.ReadRules(actor);
                float heldPower = FairyPower.Get(actor, rules);
                if (rules.Fairy.Feeling && actor.BuffManager != null
                    && Object.ReferenceEquals(actor.BuffManager.GetElement(Buff.BuffGuid), Buff)
                    && Array.IndexOf(FairyMoodlets.Depletion, Buff.BuffGuid) < 0)
                    rules.Fairy.Emotion = FairyRules.EmotionFor(FairyPower.EffectiveMood(actor) - SourceValue);
                return Math.Max(0f, Math.Min(RestoreFraction * rules.Capacity,
                    FairyPower.RecoveryLimit(rules.Capacity, rules.Fairy.Exhausted) - heldPower));
            }
        }
        public string Benefit
        {
            get
            {
                string text = JournalText.Format("Arcana.Fairy.Absorb.Benefit", MagicCostRules.Number(PowerGain),
                    MagicCostRules.Number(Bonus * 100f), MagicCostRules.Number(AbsorbEmotion.BonusHours));
                SpellKnowledgeSkill state = FairyPower.Read(actor.SimDescription, false);
                if (state != null && state.Timer(FairyPower.AbsorbEndsKey) > Sims3.Gameplay.Utilities.SimClock.CurrentTicks
                    && state.Value(FairyPower.AbsorbBonusKey) > Bonus)
                    text = JournalText.Format("Arcana.Fairy.Absorb.Stronger", MagicCostRules.Number(PowerGain),
                        MagicCostRules.Number(state.Value(FairyPower.AbsorbBonusKey) * 100f),
                        MagicCostRules.Number(Sims3.Gameplay.Utilities.SimClock.ConvertFromTicks(state.Timer(FairyPower.AbsorbEndsKey)
                            - Sims3.Gameplay.Utilities.SimClock.CurrentTicks, Sims3.Gameplay.Utilities.TimeUnit.Hours)));
                return text;
            }
        }
    }

    internal static class AbsorbEmotionDialog
    {
        internal static bool HasMoodlets(Sim target)
        {
            if (target == null || target.BuffManager == null) return false;
            foreach (BuffInstance buff in target.BuffManager.Buffs) if (MoodletAbsorption.Eligible(target, buff)) return true;
            return false;
        }
        internal static AbsorbMoodletChoice Show(Sim actor, Sim target)
        {
            if (target == null || target.BuffManager == null) return null;
            List<IAbilityChoice> choices = new List<IAbilityChoice>();
            foreach (BuffInstance buff in target.BuffManager.Buffs)
                if (MoodletAbsorption.Eligible(target, buff)) choices.Add(new AbsorbMoodletChoice(actor, target, buff));
            return AbilityChoiceDialog.Show(choices, "Arcana.Fairy.Ability.absorb_emotion.Name", "Arcana.Fairy.Absorb.MoodletColumn",
                "Arcana.Fairy.Absorb.Accept", "Arcana.Fairy.Absorb.Select") as AbsorbMoodletChoice;
        }
    }
}
