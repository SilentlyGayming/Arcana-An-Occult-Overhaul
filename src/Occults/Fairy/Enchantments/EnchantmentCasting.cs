namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::Sims3.Gameplay;
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Objects;
    using global::Sims3.Gameplay.Objects.Alchemy;
    using global::Sims3.Gameplay.Objects.FoodObjects;
    using global::Sims3.Gameplay.Objects.Insect;
    using global::Sims3.Gameplay.Objects.Fishing;
    using global::Sims3.Gameplay.Objects.Miscellaneous;
    using global::Sims3.Gameplay.Objects.Spawners;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;
    using global::Sims3.UI;
    using global::Sims3.UI.Hud;

    // Everything that decides whether one recipe can go on one object, shared by the menu, the pie test and the final recheck.
    internal static class EnchantingRules
    {
        // Spell failure follows Arcana's shared accuracy roll; a Fairy cast has no Backlash, so a miss is a plain fizzle.
        internal const bool RollsAccuracy = true;
        internal static bool IsRelic(GameObject obj) { return EnchantmentTargets.Relic(obj); }
        internal static bool Candidate(GameObject obj) { return EnchantmentTargets.Candidate(obj); }

        internal static bool CarriedBy(Sim actor, GameObject obj)
        {
            return actor != null && obj != null && actor.Inventory != null && obj.InInventory && actor.Inventory.Contains(obj);
        }

        internal static bool PlacedNear(Sim actor, GameObject obj)
        {
            return actor != null && EnchantmentRuntime.IsPlaced(obj) && actor.LotCurrent != null && obj.LotCurrent == actor.LotCurrent
                && !obj.LotCurrent.IsWorldLot;
        }

        // Whether the recipe's own requirements fit this object, ignoring the Fairy's resources.
        internal static bool Compatible(Sim actor, GameObject obj, EnchantmentRecipe recipe)
        {
            return Compatible(actor, obj, recipe, false);
        }

        // Only the running interaction can authorize its own temporarily placed Personal target.
        private static bool Compatible(Sim actor, GameObject obj, EnchantmentRecipe recipe, bool stagedPersonal)
        {
            if (recipe == null) return false;
            if (!recipe.Household) return EnchantmentTargets.Trinket(obj) && (CarriedBy(actor, obj) || stagedPersonal);
            return PlacedNear(actor, obj) && (recipe.NeedsRepairable ? EnchantmentTargets.Repairable(obj) : EnchantmentTargets.Household(obj));
        }

        internal static bool Allowed(Sim actor)
        {
            return MagicLifecycle.CastingInstalled && FairyPower.IsFairy(actor)
                && EnchantmentCatalog.UnlockedTier(FairyProgressStore.Ledger.ReadCommitted(actor.SimDescription.SimDescriptionId)) >= 0;
        }

        internal static FairyAbility Price(EnchantmentRecipe recipe, bool relic)
        {
            FairyAbility ability = new FairyAbility(recipe.Id, Rank.Novice, string.Empty, EnchantmentCatalog.BaseCost(recipe.Tier), true)
                .Tag(CostTags.Enchantment);
            return relic ? ability.Tag(CostTags.Relic) : ability;
        }

        // Dust Bunnies spends a pinch only when one is left over after the recipe's own Fairy Dust.
        internal static CostQuote Quote(Sim actor, CastingRules rules, EnchantmentRecipe recipe, GameObject target, IngredientInventory ingredients)
        {
            FairyAbility ability = Price(recipe, IsRelic(target));
            CostQuote quote = FairyCosts.Execution(actor, rules, ability);
            if (quote.DustApplied && Array.IndexOf(recipe.IngredientIds, "fairy_dust") >= 0 && ingredients.CountOf("fairy_dust") < 2)
                quote = FairyCosts.Quote(rules, ability, false);
            return quote;
        }

        // Records on the object that this cast would replace, or null when the object has room.
        internal static List<EnchantmentRecord> Displaced(Sim actor, GameObject target, PerkRecord perks)
        {
            List<EnchantmentRecord> current = EnchantmentRuntime.On(target);
            if (current.Count < FairyEnchantments.PerObject(perks, IsRelic(target))) return null;
            List<EnchantmentRecord> own = new List<EnchantmentRecord>();
            foreach (EnchantmentRecord record in current)
                if (record.Creator == actor.SimDescription.SimDescriptionId) own.Add(record);
            return own;
        }

        internal static bool NeedsSlot(Sim actor, GameObject target)
        {
            foreach (EnchantmentRecord record in EnchantmentRuntime.On(target))
                if (record.Creator == actor.SimDescription.SimDescriptionId) return false;
            return true;
        }

        // The localization key that explains why this recipe cannot be cast right now, or null when it can.
        internal static string Failure(Sim actor, GameObject target, EnchantmentRecipe recipe, PerkRecord perks, CastingRules rules,
            IngredientInventory ingredients, out CostQuote quote)
        {
            return Failure(actor, target, recipe, perks, rules, ingredients, false, out quote);
        }

        internal static string Failure(Sim actor, GameObject target, EnchantmentRecipe recipe, PerkRecord perks, CastingRules rules,
            IngredientInventory ingredients, bool stagedPersonal, out CostQuote quote)
        {
            quote = Quote(actor, rules, recipe, target, ingredients);
            if (!Compatible(actor, target, recipe, stagedPersonal)) return "Arcana.Enchant.Reason.ObjectType";
            SpellKnowledgeSkill learned = SpellKnowledge.Read(actor.SimDescription, false);
            if (learned == null || !learned.KnowsEnchantment(recipe.Id)) return "Arcana.Enchant.Reason.Unknown";
            if (!EnchantmentCatalog.Implemented(recipe)) return "Arcana.Enchant.Reason.Pending";
            if (recipe.Tier > EnchantmentCatalog.UnlockedTier(perks)) return "Arcana.Enchant.Reason.Tier";
            foreach (EnchantmentRecord record in EnchantmentRuntime.On(target))
                if (record.Recipe == recipe.Id) return "Arcana.Enchant.Reason.Duplicate";
            List<EnchantmentRecord> displaced = Displaced(actor, target, perks);
            if (displaced != null && displaced.Count == 0) return "Arcana.Enchant.Reason.Full";
            if (MagicSuppression.Blocks(actor, target)) return "Arcana.Fairy.Cast.Suppressed";
            if (ingredients.Pick(recipe.IngredientIds) == null) return "Arcana.Enchant.Reason.Ingredients";
            if (!quote.Affordable(MagicCasters.AvailablePower(actor, rules), rules.Capacity))
                return quote.FullReserve ? "Arcana.Fairy.Cast.FullReserve" : "Arcana.Cast.NotEnoughPower";
            return null;
        }


    }

    public sealed class EnchantObject : Interaction<Sim, GameObject>
    {
        public static readonly InteractionDefinition Singleton = new Definition();
        [Persistable(false)] private EnchantCastPresentation presentation;
        [Persistable(false)] private EnchantInventoryStaging staging;
        [Persistable(false)] private EnchantTrace trace;

        public override ThumbnailKey GetIconKey() { return OccultActionIcons.Thumbnail(Actor); }

        // Added once per object, and only to objects a Sim could own: carried items and objects on a lot.
        // The same definition serves the world and inventory pie menus.
        internal static void Install(GameObject target)
        {
            if (target == null || !(target.InInventory || (target.LotCurrent != null && !target.LotCurrent.IsWorldLot))) return;
            if (!EnchantingRules.Candidate(target)) return;
            Add(target, Singleton);
        }

        internal static void Add(GameObject target, InteractionDefinition definition)
        {
            if (!Has(target.Interactions, definition)) target.AddInteraction(definition, true);
            if (target.ItemComp != null && !Has(target.ItemComp.InteractionsInventory, definition))
            {
                try { target.AddInventoryInteraction(definition); }
                catch (ResetException) { throw; }
                catch (Exception error) { JournalBootstrap.ReportOnce("Adding enchantment inventory interaction", error); }
            }
        }

        internal static bool Has(List<InteractionObjectPair> pairs, InteractionDefinition definition)
        {
            if (pairs == null) return false;
            foreach (InteractionObjectPair pair in pairs)
                if (pair != null && pair.InteractionDefinition == definition) return true;
            return false;
        }

        [Persistable(false)] private bool personal, entered, updating, committed;

        protected override bool Run()
        {
            trace = EnchantTrace.Begin(Actor, Target);
            bool result = false;
            try
            {
                // A finally block cannot yield in TS3. Keep all normal recovery,
                // including failed casts and player cancellation, in this live path.
                try { result = RunCast(); }
                catch (ResetException) { if (trace != null) trace.Note("interaction reset"); throw; }
                catch (Exception error)
                {
                    if (trace != null) trace.Note("interaction exception " + error);
                    JournalBootstrap.Report("Enchanting object", error);
                }
                ReleasePresentation();
                ReturnStaged(true);
                FinishInteraction();
                return result;
            }
            finally
            {
                // Reset/exception fallback only: no animation requests here.
                try { ReleasePresentation(); }
                finally
                {
                    try { ReturnStaged(false); }
                    finally
                    {
                        try { FinishInteraction(); }
                        finally
                        {
                            EnchantTrace completedTrace = trace; trace = null;
                            if (completedTrace != null) completedTrace.Finish(Actor, Target);
                        }
                    }
                }
            }
        }

        private void FinishInteraction()
        {
            if (updating) { updating = false; EndCommodityUpdates(committed); }
            if (entered) { entered = false; StandardExit(!personal); }
        }

        private bool RunCast()
        {
            bool succeeded = false;
            if (Interrupted || !EnchantingRules.Allowed(Actor)) return Abort("entry interrupted or enchanting unavailable");
            EnchantmentRuntime.Reconcile(Actor.SimDescription);
            int emotion = 1;
            EnchantmentRecipe recipe = EnchantmentMenu.Choose(Actor, Target);
            if (recipe == null || Interrupted) return Abort("picker closed without a recipe or interaction interrupted");
            PerkRecord perks = FairyProgressStore.Ledger.ReadCommitted(Actor.SimDescription.SimDescriptionId);
            List<EnchantmentRecord> displaced = EnchantingRules.Displaced(Actor, Target, perks);
            EnchantmentRecord replaced = null;
            if (displaced != null)
            {
                replaced = EnchantmentMenu.ChooseReplaced(Actor, displaced, recipe);
                if (replaced == null) return Abort("replacement selection closed");
            }
            ulong release = 0UL;
            if (replaced == null && EnchantingRules.NeedsSlot(Actor, Target) && !EnchantmentMenu.MakeRoom(Actor, perks, out release)) return Abort("no enchantment slot selected");
            if (recipe.IsInfusion && !EnchantmentMenu.ChooseEmotion(Actor, out emotion)) return Abort("emotion selection closed");
            if (!EnchantingRules.CarriedBy(Actor, Target))
            {
                if (!Actor.RouteToObjectRadius(Target, 1.5f)) return Abort("routing to Household object failed");
                if (!Actor.RouteTurnToFace(Target.Position)) return Abort("turning to Household object failed");
            }
            CostQuote quote;
            if (!Ready(recipe, replaced, release, out quote)) return false;

            personal = !recipe.Household;
            if (personal)
            {
                StandardEntry(false); entered = true;
                BeginCommodityUpdates(); updating = true;
                if (Interrupted) return Abort("interrupted after StandardEntry");
                staging = new EnchantInventoryStaging(Actor, Target, trace);
                if (!staging.TryStage())
                {
                    staging.ReportFallback();
                    return false;
                }
            }
            if (!Ready(recipe, replaced, release, out quote)) return false;
            // Placement's native driver has been released before acquiring casting.
            int acquiredAt = System.Environment.TickCount;
            presentation = EnchantCastPresentation.Acquire(Actor, Target, true);
            if (trace != null) trace.Note("casting acquire ms=" + unchecked(System.Environment.TickCount-acquiredAt) + " success=" + (presentation != null));
            if (presentation == null) return Abort("casting presentation acquisition failed");
            mCurrentStateMachine = presentation.Graph;
            if (!entered)
            {
                StandardEntry(); entered = true;
                BeginCommodityUpdates(); updating = true;
            }
            if (trace != null) trace.State("casting begin", Actor, Target);
            presentation.Play(delegate
            {
                // The animation yields: validate every requirement again at the release event.
                // The presentation invokes this at most once, including the child fallback.
                CostQuote releaseQuote;
                if (!Ready(recipe, replaced, release, out releaseQuote)) return;
                if (trace != null) trace.State("magical release", Actor, Target);
                committed = true;
                succeeded = Complete(recipe, replaced, release, emotion, releaseQuote);
            }, trace);
            return succeeded;
        }

        private bool Abort(string reason)
        {
            if (trace != null) trace.State("abort: " + reason, Actor, Target);
            return false;
        }

        private bool Ready(EnchantmentRecipe recipe, EnchantmentRecord replaced, ulong release, out CostQuote quote)
        {
            quote = new CostQuote();
            if (Interrupted || !EnchantingRules.Allowed(Actor)) return Abort("ready: interrupted or enchanting unavailable");
            bool stagedPersonal = !recipe.Household && staging != null && staging.OwnsPlacedTarget;
            if (!stagedPersonal && !EnchantingRules.Compatible(Actor, Target, recipe)) return Abort("ready: incompatible object context");
            if (replaced != null && !FairyEnchantments.Records.Contains(replaced)) return Abort("ready: replacement no longer present");
            PerkRecord perks = FairyProgressStore.Ledger.ReadCommitted(Actor.SimDescription.SimDescriptionId);
            CastingRules rules = MagicCasters.ReadRules(Actor);
            IngredientInventory ingredients = IngredientInventory.Read(Actor, Target);
            string reason = EnchantingRules.Failure(Actor, Target, recipe, perks, rules, ingredients, stagedPersonal, out quote);
            if (reason == "Arcana.Enchant.Reason.Full" && replaced != null) reason = null;
            if (reason != null) return Abort("ready: " + reason);
            if (replaced == null && EnchantingRules.Displaced(Actor, Target, perks) != null) return Abort("ready: replacement now required");
            int limit = FairyEnchantments.Capacity(perks);
            int count = FairyEnchantments.ActiveCount(Actor.SimDescription.SimDescriptionId) - (EnchantmentMenu.Holds(Actor, release) ? 1 : 0);
            if (replaced != null || !EnchantingRules.NeedsSlot(Actor, Target) || limit < 0 || count < limit) return true;
            return Abort("ready: enchantment capacity reached");
        }

        // The only place a cast changes the game: roll, then charge, consume and record together.
        private bool Complete(EnchantmentRecipe recipe, EnchantmentRecord replaced, ulong release, int emotion, CostQuote quote)
        {
            CastingRules rules = MagicCasters.ReadRules(Actor);
            FairyAbility ability = EnchantingRules.Price(recipe, EnchantingRules.IsRelic(Target));
            bool succeeded = true, penalty = false;
            if (EnchantingRules.RollsAccuracy)
            {
                MagicSpell spell = new MagicSpell(recipe.Tier, MagicSpellKind.Spell);
                float needPenalty;
                int empty;
                CastingContext.CountNeeds(Actor, out needPenalty, out empty, null);
                float accuracy = rules.Accuracy(spell, rules.InnateAccuracy, CastingContext.EmotionPenalty(Actor), needPenalty, empty);
                succeeded = RandomUtil.RandomChance(accuracy);
                penalty = MagicCasters.ResolveBacklash(Actor, rules, spell, accuracy, true, ref succeeded);
            }
            if (trace != null) trace.Note("cast outcome=" + (succeeded ? "success" : "fizzle"));
            if (!succeeded)
            {
                // Preserve the established fizzle power charge, but the automatic Fairy Dust
                // pinch is only consumed after a successful cast. Recipe ingredients are untouched.
                quote.DustApplied = false;
                FairyPowerGate.Commit(Actor, ability, quote);
                if (penalty) MagicRecovery.Fizzle(Actor, rules);
                if (presentation != null) presentation.Result(false);
                // On a staged item the next action is pickup, not a queued shrug.
                if (staging == null || !staging.OwnsPlacedTarget)
                    Actor.PlayReaction(ReactionTypes.Shrug, ReactionSpeed.AfterInteraction);
                return false;
            }
            List<GameObject> materials = IngredientInventory.Read(Actor, Target).Pick(recipe.IngredientIds);
            if (materials == null) return false;
            List<GameObject> taken = new List<GameObject>();
            foreach (GameObject item in materials)
            {
                if (Actor.Inventory.TryToRemove(item)) { taken.Add(item); continue; }
                foreach (GameObject back in taken) Actor.Inventory.TryToAdd(back);
                return false;
            }
            foreach (GameObject item in taken) item.Destroy();
            if (replaced != null) EnchantmentRuntime.End(replaced, false);
            if (release != 0UL) EnchantmentRuntime.ReleaseGroup(Actor.SimDescription, release, staging == null);
            PerkRecord perks = FairyProgressStore.Ledger.ReadCommitted(Actor.SimDescription.SimDescriptionId);
            EnchantmentRuntime.Create(Actor, Target, recipe, emotion, perks, staging == null);
            FairyPowerGate.Commit(Actor, ability, quote);
            if (quote.FullReserve) FairyPower.StartExhaustion(Actor);
            if (presentation != null) presentation.Result(true);
            return true;
        }

        private bool Interrupted
        {
            get { return Cancelled || Actor == null || Actor.HasBeenDestroyed || Actor.HasExitReason(ExitReason.Default) || Target == null || Target.HasBeenDestroyed; }
        }

        private void ReleasePresentation()
        {
            EnchantCastPresentation old = presentation;
            presentation = null;
            mCurrentStateMachine = null;
            if (old != null) old.Dispose();
        }

        private void ReturnStaged(bool animate)
        {
            EnchantInventoryStaging old = staging;
            if (old == null) return;
            // Detach before yielding: reentrant Cleanup cannot restore an object
            // while its normal pickup is still running.
            staging = null;
            try
            {
                if (trace != null) trace.State("pickup transition after cast disposal", Actor, Target);
                bool returned = old.Return(animate);
                if (trace != null) trace.Note("pickup result=" + returned);
                if (animate && old.Moved && Target != null && !Target.HasBeenDestroyed && EnchantmentRuntime.IsEnchanted(Target))
                    EnchantmentRuntime.RefreshNow(trace);
            }
            finally { staging = null; }
        }

        public override void Cleanup()
        {
            try { ReleasePresentation(); }
            finally
            {
                try { ReturnStaged(false); }
                finally { base.Cleanup(); }
            }
        }

        public sealed class Definition : InteractionDefinition<Sim, GameObject, EnchantObject>, IHasTraitIcon, IHasMenuPathIcon
        {
            protected override string GetInteractionName(Sim actor, GameObject target, InteractionObjectPair pair)
            {
                return JournalText.Get("Arcana.Enchant.Interaction");
            }

            public ResourceKey GetTraitIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }
            public ResourceKey GetPathIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }

            protected override bool Test(Sim actor, GameObject target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                if (autonomous || actor == null || actor.IsSleeping || !EnchantingRules.Allowed(actor)) return false;
                // Installed definitions can survive a move into another inventory. Recheck live context.
                bool available = false;
                foreach (EnchantmentRecipe recipe in EnchantmentCatalog.Recipes)
                    if (EnchantingRules.Compatible(actor, target, recipe)) { available = true; break; }
                if (!available) return false;
                if (!MagicSuppression.Blocks(actor, target)) return true;
                tooltip = InteractionInstance.CreateTooltipCallback(JournalText.Get("Arcana.Fairy.Cast.Suppressed"));
                return false;
            }
        }
    }

    // A creator may lift their own enchantments; who else may do so is not settled in the design yet.
    public sealed class RemoveEnchantment : ImmediateInteraction<Sim, GameObject>
    {
        public static readonly InteractionDefinition Singleton = new Definition();

        // Only enchanted objects carry this; it is added when an enchantment is made or found.
        internal static void Install(GameObject target)
        {
            if (target != null && !target.HasBeenDestroyed && !(target is Sim)) EnchantObject.Add(target, Singleton);
        }

        internal static List<EnchantmentRecord> Own(Sim actor, GameObject target)
        {
            List<EnchantmentRecord> result = new List<EnchantmentRecord>();
            if (actor == null || actor.SimDescription == null) return result;
            foreach (EnchantmentRecord record in EnchantmentRuntime.On(target))
                if (record.Creator == actor.SimDescription.SimDescriptionId) result.Add(record);
            return result;
        }

        protected override bool Run()
        {
            List<EnchantmentRecord> own = Own(Actor, Target);
            EnchantmentRecord chosen = own.Count == 1 ? (EnchantmentMenu.Confirm(JournalText.Format("Arcana.Enchant.Remove.Confirm",
                EnchantmentText.Name(own[0].Recipe))) ? own[0] : null)
                : EnchantmentMenu.ChooseRecord(Actor, own, "Arcana.Enchant.Remove.Title", "Arcana.Enchant.Remove.Accept", "Arcana.Enchant.Remove.Prompt");
            if (chosen == null) return false;
            EnchantmentRuntime.End(chosen, true);
            return true;
        }

        public sealed class Definition : ImmediateInteractionDefinition<Sim, GameObject, RemoveEnchantment>, IHasTraitIcon, IHasMenuPathIcon
        {
            protected override string GetInteractionName(Sim actor, GameObject target, InteractionObjectPair pair)
            {
                return JournalText.Get("Arcana.Enchant.Remove.Interaction");
            }

            public ResourceKey GetTraitIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }
            public ResourceKey GetPathIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }

            protected override bool Test(Sim actor, GameObject target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                return !autonomous && MagicLifecycle.CastingInstalled && Own(actor, target).Count > 0;
            }
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::Sims3.Gameplay;
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.SimIFace;

    // Presentation only: no Fairy costs, perk state or enchantment records are managed here.
    // The caller owns the transactional release callback. A Witch interaction can reuse this
    // class later by selecting its own visual style and providing its own release action.
    internal sealed class EnchantCastPresentation : IDisposable
    {
        internal const string GraphName = "arcana_enchantcast";
        private const string GatherEffect = "ep7WizardConjureApple_main";
        private const string FairyReleaseEffect = "ep7FairyAskForDustPileBlow_main";
        private const string FairyTargetEffect = "ep7FairyBloom_main";
        private const string WitchTargetEffect = "ep7WandConversionObject_main";
        private const string FailureEffect = "ep7WandFail_main";
        private const string SuccessSound = "collect_piece";
        private const string FailureSound = "sting_ep7_toadified_fail";
        private readonly Sim actor;
        private readonly GameObject target;
        private readonly bool fairy, adult;
        private readonly FairyConjuration motion;
        internal delegate void ReleaseAction();
        private ReleaseAction release;
        private bool released, disposed;
        private EnchantTrace trace;
        private readonly List<VisualEffect> owned = new List<VisualEffect>();

        private EnchantCastPresentation(Sim actor, GameObject target, bool fairy, bool adult, FairyConjuration motion)
        {
            this.actor = actor; this.target = target; this.fairy = fairy; this.adult = adult; this.motion = motion;
        }

        internal StateMachineClient Graph { get { return motion.Graph; } }

        internal static EnchantCastPresentation Acquire(Sim actor, GameObject target, bool fairy)
        {
            bool adult = actor.SimDescription != null && actor.SimDescription.TeenOrAbove;
            // The approved clip is adult-rig only; retain the native child conjuration fallback.
            FairyConjuration motion = FairyConjuration.Acquire(actor, adult ? GraphName : FairyConjuration.DustGraph);
            return motion == null ? null : new EnchantCastPresentation(actor, target, fairy, adult, motion);
        }

        internal void Play(ReleaseAction onRelease, EnchantTrace diagnostics)
        {
            release = onRelease;
            trace = diagnostics;
            if (trace != null) trace.Note(adult ? "cast audio=private CLIP type-3 event witch_apple_appear frame=24 (engine playback; not proof of audibility)" : "cast audio=native child graph");
            if (adult)
            {
                Graph.AddOneShotScriptEventHandler(101u, OnGather);
                Graph.AddOneShotScriptEventHandler(102u, OnPulse);
                Graph.AddOneShotScriptEventHandler(103u, OnRelease);
            }
            motion.Play();
            // Child graph has no release event. Fallback also handles engines that omit events.
            ReleaseOnce();
        }

        private bool Valid { get { return !disposed && actor != null && !actor.HasBeenDestroyed && target != null && !target.HasBeenDestroyed && !actor.HasExitReason(ExitReason.Default); } }
        private void OnGather(StateMachineClient sender, IEvent evt)
        {
            if (!Valid) return;
            SustainedHand(GatherEffect);
            if (trace != null) trace.Note("cast gather event 101 received");
        }
        private void OnPulse(StateMachineClient sender, IEvent evt)
        {
            if (Valid) SustainedHand(GatherEffect);
        }
        private void OnRelease(StateMachineClient sender, IEvent evt) { ReleaseOnce(); }
        private void ReleaseOnce()
        {
            if (released || !Valid) return;
            released = true;
            if (trace != null) trace.Note("cast release reached");
            if (release != null) release();
        }

        // Feedback only after gameplay has actually committed. The carried target is not in
        // the world, so put the effect on the casting hand instead of its invalid position.
        internal void Result(bool success)
        {
            if (!Valid) return;
            if (!success)
            {
                SustainedHand(FailureEffect);
                Sound(FailureSound);
                return;
            }
            if (adult)
            {
                if (fairy) SustainedHand(FairyReleaseEffect);
                else Hand(GatherEffect, Sim.FXJoints.LeftHand);
            }
            if (!target.InInventory)
            {
                try
                {
                    VisualEffect fx = VisualEffect.Create(fairy ? FairyTargetEffect : WitchTargetEffect);
                    if (fx != null)
                    {
                        owned.Add(fx);
                        fx.SetPosAndOrient(target.Position, Vector3.UnitX, Vector3.UnitZ);
                        fx.Start();
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception error) { JournalBootstrap.ReportOnce("Enchant target effect", error); }
            }
            if (adult) Sound(SuccessSound); // Child graph already plays this sound.
        }

        private void Hand(string effect, Slot hand)
        {
            try { VisualEffect.FireOneShotEffect(effect, actor, hand, VisualEffect.TransitionType.SoftTransition); }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Enchant hand effect", error); }
        }
        // Native dust and wand-failure effects are explicitly stopped by the game; do not
        // assume these are self-terminating one-shots. Own them until the graph exits.
        private void SustainedHand(string effect)
        {
            try
            {
                VisualEffect fx = VisualEffect.Create(effect);
                if (fx == null) return;
                owned.Add(fx);
                fx.ParentTo(actor, Sim.FXJoints.LeftHand);
                fx.Start();
            }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Enchant release effect", error); }
        }
        private void Sound(string sound)
        {
            try { Audio.StartSound(sound); }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Enchant sound", error); }
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true; release = null; trace = null;
            try { motion.Dispose(); }
            finally
            {
                foreach (VisualEffect fx in owned)
                {
                    try { try { fx.Stop(VisualEffect.TransitionType.SoftTransition); } finally { fx.Dispose(); } }
                    catch (Exception error) { JournalBootstrap.ReportOnce("Cleaning enchant effect", error); }
                }
                owned.Clear();
            }
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::Sims3.Gameplay;
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;

    // One interaction owns one existing object. No copies, alarms or global exemptions
    // to personal-enchantment eligibility. Carry-capable objects use their native
    // graph; generic collectibles use PutInInventory's single_animation/event 101 contract.
    internal sealed class EnchantInventoryStaging
    {
        private readonly Sim actor;
        private readonly GameObject target;
        private readonly EnchantTrace trace;
        private bool pickupFaded;
        private bool started, placed, reserved, nativeCarry, moved, recoveringCarry;
        private bool returnAttempted, returning, emergencyAttempted;
        internal bool Moved { get { return moved; } }
        private Vector3 spot, facing;
        private string failureKey;
        internal void ReportFallback()
        {
            if (Live && Cheats.sTestingCheatsEnabled && failureKey != null)
                actor.ShowTNSIfSelectable(JournalText.Format("Arcana.Enchant.Stage.Fallback", JournalText.Get(failureKey)), Sims3.UI.StyledNotification.NotificationStyle.kGameMessagePositive, actor.ObjectId);
        }
        private bool Fail(string key) { failureKey = key; if (trace != null) trace.State(key, actor, target); return false; }
        private bool swipeReached;

        private void OnPickupReach(StateMachineClient sender, IEvent evt)
        {
            if (swipeReached) return;
            swipeReached = true;
            if (Live && !Returned && placed && target.InWorld && target.Parent == null
                && target.Position == spot && target.UseCount == 0)
            {
                // Match vanilla PutInInventory: fade at reach; transfer only once the
                // animation has finished. Avoid inventory callbacks on the animation event.
                pickupFaded = true;
                target.FadeOut(false, false);
            }
            if (trace != null) trace.State("pickup event 101", actor, target);
        }

        private void OnPlacementReach(StateMachineClient sender, IEvent evt)
        {
            if (swipeReached) return;
            swipeReached = true;
            if (!Live || !Returned || actor.HasExitReason(ExitReason.Default)) return;
            if (!World.TestObjectPlacement(target.ObjectId, TestObjectPlacementBooleans.IgnoreDiscouragementFootprints, spot, facing)) return;
            moved = true;
            actor.Inventory.RemoveByForce(target);
            if (target.InInventory || actor.Inventory.Contains(target)) return;
            target.SetPosition(spot);
            target.SetForward(facing);
            target.AddToWorld();
            target.SetOpacity(1f, 0f);
            placed = target.InWorld && target.Parent == null;
            if (trace != null) trace.State("placement event 101", actor, target);
        }

        private const string Swipe = "a2o_object_genericSwipe_x";
        private const string FloorPickup = "a_genericSwipe_pickUp_floor_x";

        // Use the native graph's clip-name parameter, not a fabricated direct-CLIP
        // wrapper. Own only this segment's driver; release it before casting starts.
        private bool Gesture(bool pickup)
        {
            StateMachineClient graph = null;
            swipeReached = false;
            try
            {
                int acquiredAt = System.Environment.TickCount;
                graph = StateMachineClient.Acquire(actor, "single_animation", AnimationPriority.kAPDefault);
                if (trace != null) trace.Note("native handling acquire ms=" + unchecked(System.Environment.TickCount-acquiredAt)
                    + " pickup=" + pickup + " success=" + (graph != null));
                if (graph == null) return false;
                graph.SetActor("x", actor);
                graph.SetParameter("AnimationClip", pickup && target is ICarryableUseGenericSwipe ? FloorPickup : Swipe);
                if (pickup) graph.AddOneShotScriptEventHandler(101u, OnPickupReach);
                else graph.AddOneShotScriptEventHandler(101u, OnPlacementReach);
                if (trace != null) trace.State(pickup ? "pickup event registered" : "placement event registered", actor, target);
                graph.EnterState("x", "Enter");
                graph.RequestState(true, "x", "Animate");
                graph.RequestState(true, "x", "Enter");
                if (trace != null) trace.Note("gesture completed pickup=" + pickup + " reach=" + swipeReached);
                return swipeReached;
            }
            catch (ResetException) { throw; }
            catch (Exception error)
            {
                if (trace != null) trace.Note("gesture exception " + error);
                JournalBootstrap.ReportOnce("Playing enchant object handling", error);
                return false;
            }
            finally { if (graph != null) graph.Dispose(); }
        }

        private bool StandingReady
        {
            get { return actor.Posture != null && actor.Posture.Satisfies(CommodityKind.Standing, null); }
        }

        private bool CanAnimatePickup() { return PickupBlockReason() == null; }
        private string PickupBlockReason()
        {
            if (!placed) return "placement not completed";
            if (!target.InWorld) return "target not in world";
            if (actor.LotCurrent != target.LotCurrent) return "different lot";
            if (target.Parent != null) return "target parented";
            Vector3 delta = target.Position - actor.Position;
            if (delta.x * delta.x + delta.z * delta.z > 4.01f) return "target outside reach bounds";
            if (World.GetRoomId(target.Position) != World.GetRoomId(actor.Position)) return "different room";
            if (!StandingReady) return "posture does not satisfy Standing";
            if (actor.GetObjectInRightHand() != null) return "right hand occupied";
            if (nativeCarry && actor.CarryStateMachine != null) return "native carry graph already active";
            return null;
        }

        internal EnchantInventoryStaging(Sim actor, GameObject target)
            : this(actor, target, null) { }
        internal EnchantInventoryStaging(Sim actor, GameObject target, EnchantTrace trace)
        { this.actor = actor; this.target = target; this.trace = trace; }

        private bool Live { get { return actor != null && !actor.HasBeenDestroyed && actor.Inventory != null && target != null && !target.HasBeenDestroyed; } }
        internal bool Returned { get { return Live && EnchantingRules.CarriedBy(actor, target); } }
        internal bool OwnsPlacedTarget
        {
            get
            {
                return started && placed && Live && !target.InInventory && target.InWorld && target.Parent == null
                    && target.LotCurrent == actor.LotCurrent && target.Position == spot
                    && reserved && target.IsActorUsingMe(actor) && target.UseCount == 1;
            }
        }

        // Ask the native placement finder to snap to the floor and check the
        // object's real footprint. Restrict its result to this room, lot and a
        // short distance in front of the actor, rather than forcing coordinates.
        private bool FindSpot(Vector3 origin, Vector3 forward, out Vector3 point, out Vector3 direction)
        {
            point = Vector3.Invalid;
            direction = forward;
            if (!Live || actor.LotCurrent == null || actor.LotCurrent.IsWorldLot) return false;
            ulong lot = actor.LotCurrent.LotId;
            float radius = 0.8f;
            IHasRouteRadius carryRadius = target as IHasRouteRadius;
            if (carryRadius != null) radius = Math.Max(radius, carryRadius.CarryRouteToObjectRadius);
            if (radius > 1.5f) return false;
            for (int i = 0; i < 3; i++)
            {
                Vector3 p = World.SnapToFloor(origin + forward * (radius + i * 0.25f));
                Vector3 f = forward;
                if (!GlobalFunctions.FindGoodLocationNearby(target, ref p, ref f)) continue;
                LotLocation location = new LotLocation();
                if (World.GetLotLocation(p, ref location) != lot || World.GetRoomId(p) != World.GetRoomId(origin)) continue;
                Vector3 offset = p - origin;
                if (offset.x * offset.x + offset.z * offset.z > 4f || offset.x * forward.x + offset.z * forward.z <= 0.15f) continue;
                LotLocation standing = new LotLocation();
                if (World.GetLotLocation(origin, ref standing) != lot || standing.mLevel != location.mLevel) continue;
                if (!World.TestObjectPlacement(target.ObjectId, TestObjectPlacementBooleans.IgnoreDiscouragementFootprints, p, f)) continue;
                point = p;
                direction = f;
                return true;
            }
            return false;
        }

        private bool FindCastingSpace()
        {
            if (FindSpot(actor.Position, actor.ForwardVector, out spot, out facing)) return true;
            if (!Live || actor.RoutingComponent == null || actor.LotCurrent == null || actor.LotCurrent.IsWorldLot) return false;
            // Bounded native placement and route planning on the current lot. Keep
            // the original in inventory until the Sim has reached usable space.
            Vector3 origin = actor.Position;
            ulong lot = actor.LotCurrent.LotId;
            LotLocation original = new LotLocation();
            World.GetLotLocation(origin, ref original);
            float[] radii = { 2f, 5f, 9f, 14f };
            foreach (float radius in radii)
            {
                for (int i = 0; i < 8; i++)
                {
                    if (!Returned || actor.HasExitReason(ExitReason.Default)) return false;
                    double angle = i * Math.PI / 4.0;
                    Vector3 forward = new Vector3((float)Math.Sin(angle), 0f, (float)Math.Cos(angle));
                    Vector3 candidate = World.SnapToFloor(origin + forward * radius);
                    LotLocation location = new LotLocation();
                    if (World.GetLotLocation(candidate, ref location) != lot || location.mLevel != original.mLevel) continue;
                    Vector3 point, direction;
                    if (!FindSpot(candidate, forward, out point, out direction)) continue;
                    Route route = actor.RoutingComponent.CreateRoute();
                    route.DoRouteFail = false;
                    if (!route.PlanToPoint(candidate).Succeeded()) continue;
                    if (trace != null) trace.Note("routing to casting space " + candidate);
                    if (!actor.RoutingComponent.DoRoute(route)) continue;
                    if (!Returned || actor.HasExitReason(ExitReason.Default) || actor.LotCurrent == null || actor.LotCurrent.LotId != lot) return false;
                    if (!actor.RouteTurnToFace(point)) continue;
                    // Footprints and furniture may have changed while routing.
                    if (FindSpot(actor.Position, actor.ForwardVector, out spot, out facing)) return true;
                }
            }
            return false;
        }

        internal bool TryStage()
        {
            if (!Returned) return Fail("Arcana.Enchant.Stage.NotCarried");
            if (actor.HasExitReason(ExitReason.Default)) return Fail("Arcana.Enchant.Stage.Interrupted");
            if (actor.SimDescription == null || !actor.SimDescription.TeenOrAbove) return Fail("Arcana.Enchant.Stage.Age");
            if (!StandingReady) return Fail("Arcana.Enchant.Stage.Posture");
            if (actor.GetObjectInRightHand() != null || actor.CarryStateMachine != null) return Fail("Arcana.Enchant.Stage.Hands");
            if (target.UseCount > (target.IsActorUsingMe(actor) ? 1 : 0)) return Fail("Arcana.Enchant.Stage.InUse");
            if (target is ICarryDestroyOnPutDown || target is IStackingCarryable) return Fail("Arcana.Enchant.Stage.Unsupported");
            if (!FindCastingSpace()) return Fail(actor.HasExitReason(ExitReason.Default) ? "Arcana.Enchant.Stage.Interrupted" : "Arcana.Enchant.Stage.NoSpace");
            if (!Returned || actor.HasExitReason(ExitReason.Default)) return Fail("Arcana.Enchant.Stage.Interrupted");
            if (!StandingReady || actor.GetObjectInRightHand() != null || actor.CarryStateMachine != null) return Fail("Arcana.Enchant.Stage.Hands");
            if (target.UseCount > (target.IsActorUsingMe(actor) ? 1 : 0)) return Fail("Arcana.Enchant.Stage.InUse");
            nativeCarry = !(target is ICarryableUseGenericSwipe) && (target is ICarryable || target is ICustomCarryable);
            started = true; // before the first native call which can remove the original
            // The current interaction can itself mark the target in use. Do not
            // mistake our own reservation for a different Sim holding the item.
            if (target.IsActorUsingMe(actor)) target.RemoveFromUseList(actor);
            if (nativeCarry)
            {
                ICarryable generic = target as ICarryable;
                moved = true;
                recoveringCarry = true;
                bool held = generic != null ? CarrySystem.PickUpFromSimInventory(actor, generic)
                    : CarrySystem.PickUpFromSimInventory(actor, (ICustomCarryable)target);
                if (trace != null) { trace.Note("native inventory retrieval=" + held); trace.State("native hand retrieval", actor, target); }
                if (!held || actor.HasExitReason(ExitReason.Default) || actor.GetObjectInRightHand() != target) return Fail("Arcana.Enchant.Stage.CarryFailed");
                // Retain the checked floor spot from before the item was parented
                // to the hand. Native PutDownOnSpot performs its own final test.
                bool putDown = CarrySystem.PutDownOnSpot(actor, spot, facing, null, 0u);
                if (trace != null) { trace.Note("native placement=" + putDown); trace.State("native placement", actor, target); }
                if (!putDown) return Fail("Arcana.Enchant.Stage.PlaceFailed");
                recoveringCarry = actor.CarryStateMachine != null;
            }
            else
            {
                if (!actor.RouteTurnToFace(spot)) return Fail("Arcana.Enchant.Stage.PlaceFailed");
                // The original leaves inventory at the reach event, not after
                // the whole gesture. A missing event aborts without a second clip.
                if (!Gesture(false) || !placed || actor.HasExitReason(ExitReason.Default))
                    return Fail("Arcana.Enchant.Stage.Interrupted");
            }
            if (!Live || target.InInventory || !target.InWorld || target.Parent != null || target.LotCurrent != actor.LotCurrent) return Fail("Arcana.Enchant.Stage.PlaceFailed");
            spot = target.Position;
            placed = true;
            // Reserve during the cast without taking over another Sim's use.
            if (target.UseCount > (target.IsActorUsingMe(actor) ? 1 : 0)) return Fail("Arcana.Enchant.Stage.InUse");
            if (!target.IsActorUsingMe(actor)) target.AddToUseList(actor);
            reserved = true;
            if (!OwnsPlacedTarget) return Fail("Arcana.Enchant.Stage.ReservationFailed");
            return true;
        }

        private void ReleaseReservation()
        {
            if (!reserved) return;
            reserved = false;
            if (Live && target.IsActorUsingMe(actor)) target.RemoveFromUseList(actor);
        }

        // Called on success, fizzle, normal cancel and exceptions. Cancellation does
        // not suppress pickup: this cleanup deliberately does not test ExitReason.Default.
        // On a simulator reset the caller requests a non-yielding recovery instead.
        internal bool Return(bool animate)
        {
            if (!started || Returned) return Returned;
            if (returning) return false;
            if (returnAttempted) return Returned;
            returnAttempted = returning = true;
            try
            {
                ReleaseReservation();
                if (!Live) return false;
                if (Returned) return true;
                // Do not steal an object transferred by external gameplay or move a
                // different object currently in the caster's hand.
                if (target.InInventory || (target.Parent != null && target.Parent != actor)
                    || (placed && target.Parent == null && target.Position != spot)
                    || target.UseCount > (target.IsActorUsingMe(actor) ? 1 : 0)) return false;
                // Temporarily mask only the player's cancel bit for the recovery
                // gesture. Other exit reasons (reset, posture, route etc.) stay intact.
                // Never allow this to re-enter the cast or commit resources.
                bool cancelled = actor.HasExitReason(ExitReason.UserCanceled);
                try
                {
                    if (animate && cancelled) actor.RemoveExitReason(ExitReason.UserCanceled);
                    if (animate && CanAnimatePickup())
                    {
                        recoveringCarry = nativeCarry;
                        if (nativeCarry && target is ICarryable)
                        {
                            bool pickedUp = CarrySystem.PickUpWithoutRouting(actor, (ICarryable)target, true);
                            if (trace != null) trace.Note("native floor pickup=" + pickedUp);
                        }
                        else if (nativeCarry && target is ICustomCarryable)
                        {
                            bool pickedUp = CarrySystem.PickUpWithoutRouting(actor, (ICustomCarryable)target, null, 0u);
                            if (trace != null) trace.Note("native custom floor pickup=" + pickedUp);
                        }
                        else if (!nativeCarry)
                        {
                            // Generic collectibles have no native hand-carry contract.
                            // Fade at reach and transfer after the single swipe completes.
                            bool reached = Gesture(true);
                            if (!reached)
                            {
                                if (trace != null) trace.State("emergency: pickup missed reach event", actor, target);
                                JournalBootstrap.ReportOnce("Enchant pickup did not reach its transfer event", new InvalidOperationException("Pickup graph completed or failed without script event 101."));
                            }
                            else if (Live && !Returned && target.InWorld && target.Parent == null && target.Position == spot)
                            {
                                bool added = actor.Inventory.TryToAdd(target);
                                if (trace != null) trace.Note("post-animation inventory transfer=" + added);
                            }
                        }
                    }
                    else if (animate && placed)
                    {
                        if (trace != null) trace.State("emergency: " + PickupBlockReason(), actor, target);
                        JournalBootstrap.ReportOnce("Enchant pickup was blocked", new InvalidOperationException("Unsafe pickup position, posture, or occupied hand; original object will be restored."));
                    }
                    if (animate && actor.GetObjectInRightHand() == target)
                    {
                        if (trace != null) trace.State("native pickup reached hand", actor, target);
                        bool stowed = CarrySystem.PutInSimInventory(actor);
                        if (trace != null) { trace.Note("native inventory stow=" + stowed); trace.State("native inventory stow completed", actor, target); }
                    }
                }
                finally { if (animate && cancelled && Live) actor.AddExitReason(ExitReason.UserCanceled); }
            }
            catch (ResetException) { throw; }
            catch (Exception error) { if (trace != null) trace.Note("retrieval exception " + error); JournalBootstrap.ReportOnce("Picking up enchanted inventory object", error); }
            finally
            {
                // Only interrupted/failed native handling reaches the emergency path.
                try { if (!Returned) RestoreDirectly(); }
                finally
                {
                    returning = false;
                    if (target != null && !target.HasBeenDestroyed && pickupFaded) target.SetOpacity(1f, 0f);
                    if (trace != null) trace.State("retrieval complete", actor, target);
                }
            }
            return Returned;
        }

        private void RestoreDirectly()
        {
            if (!Live || Returned || target.InInventory || (target.Parent != null && target.Parent != actor)
                || (placed && !recoveringCarry && target.Parent == null && target.Position != spot && target.InWorld)
                || target.UseCount > (target.IsActorUsingMe(actor) ? 1 : 0)) return;
            if (emergencyAttempted) return;
            emergencyAttempted = true;
            if (trace != null) trace.State("emergency direct restoration", actor, target);
            try
            {
                // A cancelled native pickup can leave an owned carry graph behind.
                // Release only our graph, never a different object in the Sim's hand.
                if (recoveringCarry && actor.CarryStateMachine != null &&
                    (actor.GetObjectInRightHand() == target || actor.GetObjectInRightHand() == null))
                {
                    StateMachineClient graph = actor.CarryStateMachine;
                    actor.CarryStateMachine = null;
                    try { graph.Dispose(); }
                    catch (ResetException) { throw; }
                    catch (Exception error) { JournalBootstrap.ReportOnce("Releasing interrupted carry graph", error); }
                }
                if (target.Parent == actor) target.UnParent();
                target.SetHiddenFlags(HiddenFlags.Nothing);
                if (nativeCarry) Sims3.SimIFace.Objects.EnableDropShadow(target.ObjectId, true);
                if (target.IsActorUsingMe(actor)) target.RemoveFromUseList(actor);
                // TryToAdd handles removing the object from the scene. Never destroy
                // or spawn a replacement if inventory insertion fails.
                bool restored = actor.Inventory.TryToAdd(target);
                target.SetOpacity(1f, 0f);
                if (!restored)
                {
                    if (!target.InWorld || !placed || recoveringCarry)
                    {
                        // Native Inventory.ForceAdd also falls back to a safe world location.
                        // Prefer the checked original spot, otherwise ask the placement engine.
                        if (spot != Vector3.Invalid && World.TestObjectPlacement(target.ObjectId, TestObjectPlacementBooleans.IgnoreDiscouragementFootprints, spot, actor.ForwardVector))
                        {
                            target.SetPosition(spot); target.SetForward(actor.ForwardVector); target.AddToWorld();
                        }
                        else GlobalFunctions.PlaceAtGoodLocation(target, new World.FindGoodLocationParams(actor.Position), false);
                    }
                    if (target.InWorld) target.FadeIn(false);
                    JournalBootstrap.ReportOnce("Returning enchanted inventory object", new InvalidOperationException("Inventory refused original object; attempted safe world placement."));
                }
            }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Restoring enchanted inventory object", error); }
        }
    }
}
