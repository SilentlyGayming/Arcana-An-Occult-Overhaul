namespace SupernaturalExpanded.Journal
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using Sims3.Gameplay;
    using Sims3.Gameplay.Abstracts;
    using Sims3.Gameplay.ActorSystems;
    using Sims3.Gameplay.Actors;
    using Sims3.Gameplay.Autonomy;
    using Sims3.Gameplay.CAS;
    using Sims3.Gameplay.Interactions;
    using Sims3.Gameplay.Socializing;
    using Sims3.Gameplay.Utilities;
    using Sims3.SimIFace;
    using Sims3.UI.Hud;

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

    // Shared gate and commit for Arcana's own Fairy powers, using the same quote as the Grimoire.
    internal static class FairyPowerGate
    {
        internal static bool Test(Sim actor, Sim target, string id, bool autonomous, ref GreyedOutTooltipCallback tooltip)
        {
            if (autonomous || !MagicLifecycle.CastingInstalled || actor == null || target == null || target.SimDescription == null) return false;
            FairyAbility ability = FairyAbilityCatalog.Find(id);
            string reason;
            if (FairyAbilityRules.Allows(actor, ability, target, out reason)) return true;
            if (reason != null) tooltip = InteractionInstance.CreateTooltipCallback(reason);
            return false;
        }

        internal static bool Ready(Sim actor, Sim target, string id, out CostQuote quote)
        {
            return Ready(actor, target, FairyAbilityCatalog.Find(id), out quote);
        }

        internal static bool Ready(Sim actor, Sim target, FairyAbility ability, out CostQuote quote)
        {
            CastingRules rules = MagicCasters.ReadRules(actor);
            quote = FairyCosts.Execution(actor, rules, ability);
            string reason;
            return FairyAbilityRules.Allows(actor, ability, target, out reason);
        }

        internal static void Commit(Sim actor, string id, CostQuote quote)
        {
            Commit(actor, FairyAbilityCatalog.Find(id), quote);
        }

        internal static void Commit(Sim actor, FairyAbility ability, CostQuote quote)
        {
            FairyAbilityRules.Charge(actor, ability, quote);
        }

        internal static string Name(string id) { return JournalText.Get("Arcana.Fairy.Ability." + id + ".Name"); }

        internal static bool Human(Sim sim)
        {
            return sim != null && !sim.HasBeenDestroyed && sim.SimDescription != null && sim.SimDescription.IsHuman && sim.BuffManager != null;
        }

        internal static int EmotionOf(Sim sim) { return FairyRules.EmotionFor(FairyPower.EffectiveMood(sim)); }
    }

    // Uses an isolated slower conjuration graph with native Fairy Dust clip events.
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
        {
            FairyConjuration old = presentation;
            presentation = null;
            mCurrentStateMachine = null;
            if (old != null) old.Dispose();
        }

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

    // Sweet Tooth: free, usable below zero, once per target per caster every six Sim hours.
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
                    tooltip = InteractionInstance.CreateTooltipCallback(JournalText.Get("Arcana.Fairy.Absorb.Locked"));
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

    // Drinking is allowed below zero and needs no committed perk beyond owning a bottle.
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

    // Sends the Fairy's own mood to a Sim; Catching Feelings doubles it and reaches the whole room for a day.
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

    // Twist Fortune grants the game's own Feeling Lucky or Feeling Unlucky for a day.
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

    // A lasting bond holds +40 or -40 Mood on another Sim until released; each bond adds 10% regeneration, up to three.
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

        // Bonded Sims keep their moodlet while the bond lasts; bonds to Sims who no longer exist are dropped.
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
}

namespace SupernaturalExpanded.Journal
{
    using System;
    using System.Collections.Generic;
    using Sims3.Gameplay.ActorSystems;
    using Sims3.Gameplay.Actors;
    using Sims3.SimIFace;
    using Sims3.UI;
    using Sims3.UI.Hud;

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

namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.ActorSystems;

    // Consume precisely the moodlet previewed by a picker, never a replacement with the same ID.
    internal static class MoodletAbsorption
    {
        // Use actual native timers, not UITimeoutCount: the HUD can estimate a
        // countdown for an endless motive/status buff. No list of moodlet IDs.
        internal static bool Eligible(Sim owner, BuffInstance buff)
        {
            if (owner == null || owner.HasBeenDestroyed || owner.BuffManager == null || buff == null || buff.mBuff == null) return false;
            if (buff.UIBuffPolarity != 0 || buff.EffectValue <= 0f || buff.PermaMoodlet || buff.mTimeoutPaused) return false;
            // These are source CATEGORIES, not a good/bad moodlet catalog.
            // A status/proximity source can renew a finite timer indefinitely.
            if (buff.BuffOrigin == Origin.FromPregnancy || buff.BuffOrigin == Origin.FromAttractiveCompany) return false;
            if (!FiniteTimer(buff.TimeoutCount)) return false;
            // Need-driven effects and buffs actively supplied by objects must
            // not be eaten while their source would immediately replace them.
            if (buff.mBuff.SolveCommodity != Sims3.Gameplay.Autonomy.CommodityKind.None) return false;
            foreach (BuffManager.BuffSourceInfo source in owner.BuffManager.GetBuffSourceList((BuffNames)buff.BuffGuid))
                if (source != null && (source.InInventory || !FiniteTimer(source.Timeleft))) return false;
            return true;
        }

        private static bool FiniteTimer(float minutes)
        { return minutes > 0f && minutes < float.MaxValue && !float.IsNaN(minutes) && !float.IsInfinity(minutes); }

        internal static bool Consume(Sim target, BuffInstance expected, float effect)
        {
            if (!Eligible(target, expected)) return false;
            if (!Object.ReferenceEquals(target.BuffManager.GetElement(expected.BuffGuid), expected) || expected.EffectValue != effect) return false;
            target.BuffManager.RemoveElement(expected.BuffGuid);
            return !target.BuffManager.HasElement(expected.BuffGuid);
        }
    }

    // Match the native HUD's localization parameters, using the moodlet's OWNER
    // rather than the selected caster (the picker also supports other Sims).
    internal static class MoodletText
    {
        internal static string Name(Sim owner, BuffInstance buff)
        {
            return Sims3.Gameplay.UI.Responder.Instance.LocalizationModel.LocalizeString(owner.IsFemale,
                buff.mBuffName, new object[] { owner, buff.BuffNameParameter3 });
        }
        internal static string Description(Sim owner, BuffInstance buff)
        {
            bool[] genders = buff.TargetSim == null ? new bool[] { owner.IsFemale }
                : new bool[] { owner.IsFemale, buff.TargetSim.IsFemale };
            return Sims3.Gameplay.UI.Responder.Instance.LocalizationModel.LocalizeString(genders,
                buff.InstanceDescription, new object[] { owner, buff.TargetSim, buff.DescriptionParameter3 });
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.SimIFace;
    using global::Sims3.UI.Hud;

    internal static class FairyMoodlets
    {
        private const float Indefinite = OccultMoodlets.Indefinite;

        private static OccultMoodlet Moodlet(string name, int mood, float hours, params BuffNames[] donors)
        { return new OccultMoodlet(name, Id(name), mood, hours, null, donors); }

        internal static readonly OccultMoodlet[] All =
        {
            Moodlet("EmotionallyDrained", -15, Indefinite, BuffNames.Tired),
            Moodlet("FadingSpirit", -30, Indefinite, BuffNames.Tired),
            Moodlet("FadingAway", -60, Indefinite, BuffNames.Tired),
            Moodlet("Exhaustion", 0, CastingRules.ExhaustionDays * 24f, BuffNames.Tired),
            Moodlet("Elfshot", -15, 6f, BuffNames.Nauseous),
            Moodlet("WorldUndone", 0, 72f, BuffNames.FeelingLucky),
            Moodlet("BottledDelight", 20, 12f, BuffNames.WishHappiness),
            Moodlet("BottledGloom", -20, 12f, BuffNames.FeelingUnlucky),
            Moodlet("ProjectedDelight", 15, 6f, BuffNames.WishHappiness),
            Moodlet("ProjectedGloom", -15, 6f, BuffNames.FeelingUnlucky),
            Moodlet("LastingJoy", 40, Indefinite, BuffNames.WishHappiness),
            Moodlet("LastingSorrow", -40, Indefinite, BuffNames.FeelingUnlucky),
            Moodlet("EnchantedDelight", 20, Indefinite, BuffNames.WishHappiness),
            Moodlet("EnchantedGloom", -20, Indefinite, BuffNames.FeelingUnlucky),
            Moodlet("EnchantedLuck", 10, Indefinite, BuffNames.FeelingLucky),
            Moodlet("EnchantedGuest", 10, Indefinite, BuffNames.NewFriend),
            Moodlet("EnchantedTemper", -10, Indefinite, BuffNames.Awkward),
            Moodlet("EnchantedDaywalker", 0, Indefinite, BuffNames.Sparkly),
        };

        internal static readonly BuffNames EmotionallyDrained = Id("EmotionallyDrained");
        internal static readonly BuffNames FadingSpirit = Id("FadingSpirit");
        internal static readonly BuffNames FadingAway = Id("FadingAway");
        internal static readonly BuffNames Exhaustion = Id("Exhaustion");
        internal static readonly BuffNames WorldUndone = Id("WorldUndone");
        internal static readonly BuffNames[] Depletion = { EmotionallyDrained, FadingSpirit, FadingAway };

        internal static BuffNames Id(string name)
        { return (BuffNames)ResourceUtils.HashString64("ArcanaFairy:" + name); }

        internal static OccultMoodlet Find(string name) { return OccultMoodlets.Find(All, name); }

        internal static void Register()
        {
            foreach (OccultMoodlet moodlet in All)
            {
                if (BuffManager.BuffDictionary.ContainsKey((ulong)moodlet.Id)) continue;
                string key = "Arcana.Fairy.Moodlet." + moodlet.Name;
                Buff.BuffData data = OccultMoodlets.Data(moodlet, key);
                data.mProductVersion = ProductVersion.EP7;
                OccultMoodlets.Add(moodlet.Id, moodlet.Name == "EnchantedDaywalker" ? (Buff)new BuffEnchantedDaywalker(data) : new Buff(data), key + ".Name");
            }
        }

        internal static bool Give(Sim sim, BuffNames id, float minutes)
        {
            if (sim == null || sim.BuffManager == null) return false;
            BuffInstance template;
            if (!BuffManager.BuffDictionary.TryGetValue((ulong)id, out template)) return false;
            sim.BuffManager.RemoveElement(id);
            return sim.BuffManager.AddElementIgnoreDelay(id, template.EffectValue, minutes, Source(id));
        }

        internal static bool Give(Sim sim, string name, float strength)
        {
            OccultMoodlet moodlet = Find(name);
            if (moodlet == null || sim == null || sim.BuffManager == null) return false;
            sim.BuffManager.RemoveElement(moodlet.Id);
            int mood = (int)Math.Round(moodlet.Mood * Math.Max(0f, strength));
            return sim.BuffManager.AddElementIgnoreDelay(moodlet.Id, mood, moodlet.Hours * 60f, Source(moodlet.Id));
        }

        // Enchantment descriptions carry their own localized source line. Origin.None
        // prevents the native HUD from also appending its generic From Fairy label.
        internal static Origin Source(BuffNames id)
        {
            return id == Id("EnchantedDelight") || id == Id("EnchantedGloom") || id == Id("EnchantedLuck")
                || id == Id("EnchantedGuest") || id == Id("EnchantedTemper") || id == Id("EnchantedDaywalker") ? Origin.None : Origin.FromFairy;
        }

        // Exactly one depletion moodlet, replaced as thresholds are crossed and removed above zero.
        internal static void UpdateDepletion(Sim sim, CastingRules rules, float power)
        {
            if (sim.BuffManager == null) return;
            BuffNames wanted = BuffNames.Undefined;
            if (rules.Fairy.Feeling && power <= 0f)
                wanted = power > -25f ? EmotionallyDrained : power > -50f ? FadingSpirit : FadingAway;
            foreach (BuffNames depletion in Depletion)
                if (depletion != wanted && sim.BuffManager.HasElement(depletion)) sim.BuffManager.RemoveElement(depletion);
            if (wanted != BuffNames.Undefined && !sim.BuffManager.HasElement(wanted)) Give(sim, wanted, -1f);
            if (power <= FairyPower.StarvationDeath && FairyPower.CanStarve(sim, rules)) Starve(sim);
        }

        private static void Starve(Sim sim)
        {
            if (sim.SimDescription == null || sim.SimDescription.IsDead) return;
            if (!Enum.IsDefined(typeof(SimDescription.DeathType), "Starve"))
            {
                JournalBootstrap.ReportOnce("Magical starvation", new InvalidOperationException("The native starvation death type is missing."));
                return;
            }
            sim.Kill((SimDescription.DeathType)Enum.Parse(typeof(SimDescription.DeathType), "Starve"));
        }
    }
}
