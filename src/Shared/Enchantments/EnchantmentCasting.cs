namespace Arcana
{
    using global::System;
    using global::System.Collections.Generic;
    using global::Sims3.Gameplay;
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.SimIFace;

    internal static class EnchantingRules
    {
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

        internal static bool Compatible(Sim actor, GameObject obj, EnchantmentRecipe recipe)
        {
            return Compatible(actor, obj, recipe, false);
        }

        // Only the running interaction can authorize its own temporarily placed Personal target.
        private static bool Compatible(Sim actor, GameObject obj, EnchantmentRecipe recipe, bool stagedPersonal)
        {
            if (!EnchantmentCatalog.Offered(recipe)) return false;
            if (!recipe.Household) return EnchantmentTargets.Trinket(obj) && (CarriedBy(actor, obj) || stagedPersonal);
            return PlacedNear(actor, obj) && (recipe.NeedsRepairable ? EnchantmentTargets.Repairable(obj) : EnchantmentTargets.Household(obj));
        }

        internal static bool Allowed(Sim actor)
        {
            return MagicLifecycle.CastingInstalled && FairyPower.IsFairy(actor)
                && EnchantmentCatalog.UnlockedTier(FairyProgressStore.Ledger.ReadCommitted(actor.SimDescription)) >= 0;
        }

        internal static FairyAbility Price(EnchantmentRecipe recipe, bool relic)
        {
            FairyAbility ability = new FairyAbility(recipe.Id, Rank.Novice, string.Empty, EnchantmentCatalog.BaseCost(recipe.Tier), true)
                .Tag(CostTags.Enchantment);
            return relic ? ability.Tag(CostTags.Relic) : ability;
        }

        internal static CostQuote Quote(Sim actor, CastingRules rules, EnchantmentRecipe recipe, GameObject target, IngredientInventory ingredients)
        {
            if (ArcanaCheats.FreeEnchanting) return new CostQuote { Kind = ChargeKind.Free };
            FairyAbility ability = Price(recipe, IsRelic(target));

            int requiredDust = 0;
            foreach (string id in recipe.IngredientIds) if (id == "fairy_dust") requiredDust++;
            return FairyCosts.Quote(rules, ability, ingredients.CountOf("fairy_dust") > requiredDust);
        }

        internal static string[] WithDiscountDust(EnchantmentRecipe recipe)
        {
            string[] ids = new string[recipe.IngredientIds.Length + 1];
            Array.Copy(recipe.IngredientIds, ids, recipe.IngredientIds.Length);
            ids[ids.Length - 1] = "fairy_dust";
            return ids;
        }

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
            // Never consume or overwrite a bound object while its saved recipe is unavailable.
            if (EnchantmentRuntime.HasUnknown(target)) return "Arcana.Enchant.Reason.Full";
            SpellKnowledgeSkill learned = SpellKnowledge.Read(actor.SimDescription, false);
            if (learned == null || !learned.KnowsEnchantment(recipe.Id)) return "Arcana.Enchant.Reason.Unknown";
            if (recipe.Tier > EnchantmentCatalog.UnlockedTier(perks)) return "Arcana.Enchant.Reason.Tier";
            foreach (EnchantmentRecord record in EnchantmentRuntime.On(target))
                if (record.Recipe == recipe.Id) return "Arcana.Enchant.Reason.Duplicate";
            List<EnchantmentRecord> displaced = Displaced(actor, target, perks);
            if (displaced != null && displaced.Count == 0) return "Arcana.Enchant.Reason.Full";
            if (MagicSuppression.Blocks(actor, target)) return "Arcana.Fairy.Cast.Suppressed";
            if (quote.Kind != ChargeKind.Free && ingredients.Pick(recipe.IngredientIds) == null) return "Arcana.Enchant.Reason.Ingredients";
            if (!quote.Affordable(actor, rules))
                return quote.FullReserve ? "Arcana.Fairy.Cast.FullReserve" : "Arcana.Cast.NotEnoughPower";
            return null;
        }
    }

    public sealed class EnchantObject : Interaction<Sim, GameObject>
    {
        public static readonly InteractionDefinition Singleton = new Definition();
        [Persistable(false)] private EnchantCastPresentation presentation;
        [Persistable(false)] private EnchantInventoryStaging staging;

        public override ThumbnailKey GetIconKey() { return OccultActionIcons.Thumbnail(Actor); }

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

        [Persistable(false)] private bool personal, entered, updating, committed, castSucceeded, cleanupStarted;

        protected override bool Run()
        {
            bool result = false;
            ResetException reset = null;
            try
            {
                // Normal recovery is allowed to animate; reset recovery must not yield.
                try { result = RunCast(); }
                catch (ResetException) { throw; }
                catch (Exception error)
                {
                    JournalBootstrap.Report("Enchanting object", error);
                }
                ReleasePresentation();
                ReturnStaged(true);
                FinishInteraction();
            }
            catch (ResetException error) { reset = error; }
            catch (Exception error) { JournalBootstrap.Report("Finishing enchantment interaction", error); }
            finally
            {
                TryCleanup(ReleasePresentation, ref reset);
                TryCleanup(delegate { ReturnStaged(false); }, ref reset);
                TryCleanup(FinishInteraction, ref reset);
                if (reset != null) throw reset;
            }
            return result || castSucceeded;
        }

        private delegate void CleanupStep();
        private static void TryCleanup(CleanupStep step, ref ResetException reset)
        {
            try { step(); }
            catch (ResetException error) { if (reset == null) reset = error; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Cleaning up enchantment interaction", error); }
        }

        private void FinishInteraction()
        {
            if (updating) { updating = false; EndCommodityUpdates(committed); }
            if (entered) { entered = false; StandardExit(!personal); }
        }

        private bool RunCast()
        {
            bool succeeded = false;
            if (Interrupted || !EnchantingRules.Allowed(Actor)) return false;
            EnchantmentRuntime.Reconcile(Actor.SimDescription);
            List<EnchantmentRecord> castWorld = FairyEnchantments.Records;
            int emotion = 1;
            EnchantmentRecipe recipe = EnchantmentMenu.Choose(Actor, Target);
            if (recipe == null || Interrupted) return false;
            PerkRecord perks = FairyProgressStore.Ledger.ReadCommitted(Actor.SimDescription);
            List<EnchantmentRecord> displaced = EnchantingRules.Displaced(Actor, Target, perks);
            EnchantmentRecord replaced = null;
            if (displaced != null)
            {
                replaced = EnchantmentMenu.ChooseReplaced(Actor, displaced, recipe);
                if (replaced == null) return false;
            }
            ulong release = 0UL;
            if (replaced == null && EnchantingRules.NeedsSlot(Actor, Target) && !EnchantmentMenu.MakeRoom(Actor, perks, out release)) return false;
            if (recipe.IsInfusion && !EnchantmentMenu.ChooseEmotion(Actor, out emotion)) return false;
            if (!EnchantingRules.CarriedBy(Actor, Target))
            {
                if (!Actor.RouteToObjectRadius(Target, 1.5f)) return false;
                if (!Actor.RouteTurnToFace(Target.Position)) return false;
            }
            CostQuote quote;
            if (!object.ReferenceEquals(castWorld, FairyEnchantments.sRecords) || !Ready(recipe, replaced, release, out quote)) return false;

            personal = !recipe.Household;
            if (personal)
            {
                StandardEntry(false); entered = true;
                BeginCommodityUpdates(); updating = true;
                if (Interrupted) return false;
                staging = new EnchantInventoryStaging(Actor, Target);
                if (!staging.TryStage()) return false;
            }
            if (!object.ReferenceEquals(castWorld, FairyEnchantments.sRecords) || !Ready(recipe, replaced, release, out quote)) return false;

            presentation = EnchantCastPresentation.Acquire(Actor, Target, true);
            if (presentation == null) return false;
            mCurrentStateMachine = presentation.Graph;
            if (!entered)
            {
                StandardEntry(); entered = true;
                BeginCommodityUpdates(); updating = true;
            }
            presentation.Play(delegate
            {
                // The animation yields: validate every requirement again at the release event.
                // The presentation invokes this at most once, including the child fallback.
                CostQuote releaseQuote;
                if (!object.ReferenceEquals(castWorld, FairyEnchantments.sRecords) || !Ready(recipe, replaced, release, out releaseQuote)) return;
                if (!committed) succeeded = Complete(recipe, replaced, release, emotion, releaseQuote);
            });
            return succeeded;
        }

        private bool Ready(EnchantmentRecipe recipe, EnchantmentRecord replaced, ulong release, out CostQuote quote)
        {
            return Ready(recipe, replaced, release, null, out quote);
        }

        private bool Ready(EnchantmentRecipe recipe, EnchantmentRecord replaced, ulong release, IngredientInventory reservedIngredients, out CostQuote quote)
        {
            quote = new CostQuote();
            if (Interrupted || !MagicLifecycle.CastingInstalled || !FairyPower.IsFairy(Actor)) return false;
            PerkRecord perks = FairyProgressStore.Ledger.ReadCommitted(Actor.SimDescription);
            if (EnchantmentCatalog.UnlockedTier(perks) < 0) return false;
            bool stagedPersonal = !recipe.Household && staging != null && staging.OwnsPlacedTarget;
            if (!recipe.Household && staging != null && !stagedPersonal) return false;
            if (!stagedPersonal && !EnchantingRules.Compatible(Actor, Target, recipe)) return false;
            if (replaced != null && !FairyEnchantments.Records.Contains(replaced)) return false;
            CastingRules rules = MagicCasters.ReadRules(Actor, perks);
            IngredientInventory ingredients = reservedIngredients ?? IngredientInventory.Read(Actor, Target);
            string reason = EnchantingRules.Failure(Actor, Target, recipe, perks, rules, ingredients, stagedPersonal, out quote);
            if (reason != null) return false;
            List<EnchantmentRecord> displaced = EnchantingRules.Displaced(Actor, Target, perks);
            if (replaced == null ? displaced != null : displaced == null || !displaced.Contains(replaced))
                return false;
            int limit = FairyEnchantments.Capacity(perks);
            bool needsSlot = EnchantingRules.NeedsSlot(Actor, Target);
            int count = FairyEnchantments.ActiveCount(Actor.SimDescription.SimDescriptionId);
            if (release != 0UL)
            {
                if (!EnchantmentMenu.Holds(Actor, release) || !needsSlot || limit < 0 || count < limit)
                    return false;
                count--;
            }
            if (replaced != null || !needsSlot || limit < 0 || count < limit) return true;
            return false;
        }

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
            if (!succeeded)
            {
                quote.DustApplied = false;
                FairyPowerGate.Commit(Actor, ability, quote);
                committed = true;
                if (penalty) MagicRecovery.Fizzle(Actor, rules);
                if (presentation != null) presentation.Result(false);
                // On a staged item the next action is pickup, not a queued shrug.
                if (staging == null || !staging.OwnsPlacedTarget)
                    Actor.PlayReaction(ReactionTypes.Shrug, ReactionSpeed.AfterInteraction);
                return false;
            }
            IngredientInventory ingredients = IngredientInventory.Read(Actor, Target);

            if (!Ready(recipe, replaced, release, ingredients, out quote)) return false;
            List<GameObject> materials = quote.Kind == ChargeKind.Free ? new List<GameObject>()
                : ingredients.Pick(quote.DustApplied ? EnchantingRules.WithDiscountDust(recipe) : recipe.IngredientIds);
            if (materials == null) return false;
            List<EnchantmentRecord> worldRecords = FairyEnchantments.Records;
            EnchantMaterialReservation reservation = new EnchantMaterialReservation(Actor, worldRecords);
            try
            {
                if (!reservation.Take(materials)) return false;
                CostQuote checkedQuote;
                if (!reservation.Intact || !object.ReferenceEquals(worldRecords, FairyEnchantments.sRecords)
                    || !Ready(recipe, replaced, release, ingredients, out checkedQuote)
                    || checkedQuote.Kind != quote.Kind || checkedQuote.Upfront != quote.Upfront || checkedQuote.DustApplied != quote.DustApplied
                    || !reservation.Intact) return false;
                PerkRecord perks = FairyProgressStore.Ledger.ReadCommitted(Actor.SimDescription);
                rules = MagicCasters.ReadRules(Actor, perks);
                List<EnchantmentRecord> ended;
                EnchantmentRecord record = EnchantmentRuntime.CommitCast(Actor, Target, recipe, emotion, perks, rules, quote,
                    replaced, release, worldRecords, out ended);
                if (record == null) return false;
                // The managed mutation is complete. Never refund or destroy the new record
                // because a later native Destroy, visual, or refresh callback fails.
                committed = castSucceeded = true;
                reservation.Consume();
                reservation.Restore();
                try { EnchantmentRuntime.FinishCast(record, Target, ended, staging == null); }
                catch (ResetException) { throw; }
                catch (Exception error) { JournalBootstrap.Report("Refreshing committed enchantment", error); }
                FairyPower.PinNative(Actor);
                if (quote.FullReserve) FairyMoodlets.Give(Actor, FairyMoodlets.Exhaustion, CastingRules.ExhaustionDays * 24f * 60f);
                JournalBootstrap.RefreshMeter();
                if (presentation != null) presentation.Result(true);
                return true;
            }
            finally { reservation.Restore(); }
        }

        private bool Interrupted
        {
            get { return cleanupStarted || Cancelled || Actor == null || Actor.HasBeenDestroyed || Actor.HasExitReason(ExitReason.Default) || Target == null || Target.HasBeenDestroyed; }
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
            // Prevent cleanup from starting a second pickup.
            staging = null;
            try
            {
                old.Return(animate);
                if (animate && old.Moved && Target != null && !Target.HasBeenDestroyed && EnchantmentRuntime.IsEnchanted(Target))
                    EnchantmentRuntime.RefreshNow();
            }
            finally { staging = null; }
        }

        public override void Cleanup()
        {
            cleanupStarted = true;
            ResetException reset = null;
            TryCleanup(ReleasePresentation, ref reset);
            TryCleanup(delegate { ReturnStaged(false); }, ref reset);
            try { base.Cleanup(); }
            catch (ResetException error) { if (reset == null) reset = error; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Cleaning up native enchantment interaction", error); }
            if (reset != null) throw reset;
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

    public sealed class RemoveEnchantment : ImmediateInteraction<Sim, GameObject>
    {
        public static readonly InteractionDefinition Singleton = new Definition();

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

    // This class owns presentation; its caller commits gameplay through the release callback.
    internal sealed class EnchantCastPresentation : IDisposable
    {
        internal const string GraphName = "arcana_enchantcast";
        private const string GatherEffect = "ep7WizardConjureApple_main";
        private const string FairyReleaseEffect = "ep7FairyAskForDustPileBlow_main";
        private const string FairyTargetEffect = "ep7FairyBloom_main";
        private const string WitchTargetEffect = "ep7WandConversionObject_main";
        private const string FailureEffect = "ep7WandFail_main";

        private const string CastingSound = "fx_wand_wave_start";
        private const string SuccessSound = "collect_piece";
        private const string FailureSound = "sting_ep7_toadified_fail";
        private readonly Sim actor;
        private readonly GameObject target;
        private readonly bool fairy, adult;
        private readonly FairyConjuration motion;
        internal delegate void ReleaseAction();
        private ReleaseAction release;
        private bool released, disposed;
        private uint castingSoundHandle;
        private readonly List<VisualEffect> owned = new List<VisualEffect>();

        private EnchantCastPresentation(Sim actor, GameObject target, bool fairy, bool adult, FairyConjuration motion)
        {
            this.actor = actor; this.target = target; this.fairy = fairy; this.adult = adult; this.motion = motion;
        }

        internal StateMachineClient Graph { get { return motion.Graph; } }

        internal static EnchantCastPresentation Acquire(Sim actor, GameObject target, bool fairy)
        {
            bool adult = actor.SimDescription != null && actor.SimDescription.TeenOrAbove;
            // Children use their own conjuring animation.
            FairyConjuration motion = FairyConjuration.Acquire(actor, adult ? GraphName : FairyConjuration.DustGraph);
            return motion == null ? null : new EnchantCastPresentation(actor, target, fairy, adult, motion);
        }

        internal void Play(ReleaseAction onRelease)
        {
            release = onRelease;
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

            try { castingSoundHandle = Audio.StartSound(CastingSound, actor.Position); }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Enchant casting sound", error); }
        }
        private void StopCastingSound()
        {
            uint handle = castingSoundHandle;
            castingSoundHandle = 0u;
            if (handle == 0u) return;
            try { Audio.StopSound(handle); }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Stopping enchant casting sound", error); }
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
            StopCastingSound();
            if (release != null) release();
        }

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
                        try
                        {
                            fx.SetPosAndOrient(target.Position, Vector3.UnitX, Vector3.UnitZ);
                            if (fx.Start()) { owned.Add(fx); fx = null; }
                        }
                        finally { if (fx != null) fx.Dispose(); }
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
        // Keep native dust and failure effects until the graph exits, then stop them explicitly.
        private void SustainedHand(string effect)
        {
            try
            {
                VisualEffect fx = VisualEffect.Create(effect);
                if (fx == null) return;
                try
                {
                    if (fx.ParentTo(actor, Sim.FXJoints.LeftHand) && fx.Start())
                    { owned.Add(fx); fx = null; }
                }
                finally { if (fx != null) fx.Dispose(); }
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
            disposed = true; release = null;
            try
            {
                try { StopCastingSound(); }
                finally { motion.Dispose(); }
            }
            finally
            {
                ResetException reset = null;
                foreach (VisualEffect fx in owned)
                {
                    try { try { fx.Stop(VisualEffect.TransitionType.SoftTransition); } finally { fx.Dispose(); } }
                    catch (ResetException error) { if (reset == null) reset = error; }
                    catch (Exception error) { JournalBootstrap.ReportOnce("Cleaning enchant effect", error); }
                }
                owned.Clear();
                if (reset != null) throw reset;
            }
        }
    }

    internal sealed class EnchantMaterialReservation
    {
        private readonly Sim actor;
        private readonly Sims3.Gameplay.Inventory inventory;
        private readonly List<GameObject> attempted = new List<GameObject>();
        private readonly List<EnchantmentRecord> worldRecords;

        internal EnchantMaterialReservation(Sim actor, List<EnchantmentRecord> worldRecords)
        { this.actor = actor; inventory = actor.Inventory; this.worldRecords = worldRecords; }

        private bool SameWorld { get { return object.ReferenceEquals(worldRecords, FairyEnchantments.sRecords); } }

        // Native Inventory.AddInternal can purge ordinary objects when adding to an NPC.
        internal static bool SafeToReturn(Sim actor, GameObject item)
        { return actor != null && (!actor.IsNPC || item is Sims3.Gameplay.INonPurgeableFromNPCInventory); }

        private static bool Detached(GameObject item)
        {
            return item != null && !item.HasBeenDestroyed && !item.InInventory && !item.InWorld && item.Parent == null
                && (item.ItemComp == null || item.ItemComp.InventoryParent == null);
        }

        internal bool Take(List<GameObject> items)
        {
            if (inventory == null) return false;
            foreach (GameObject item in items)
            {
                if (!Intact || item == null || item.HasBeenDestroyed || !inventory.Contains(item) || EnchantmentRuntime.IsBound(item)) return false;
                attempted.Add(item);
                bool removed = inventory.TryToRemove(item);
                bool detached = Detached(item);
                if (!removed || !detached) return false;
            }
            return Intact;
        }

        internal bool Intact
        {
            get
            {
                if (!SameWorld || actor == null || actor.HasBeenDestroyed || actor.Inventory != inventory) return false;
                foreach (GameObject item in attempted) if (!Detached(item)) return false;
                return true;
            }
        }

        private void RestoreOne(GameObject item)
        {
            if (!Detached(item))
            {
                if (item != null && !item.HasBeenDestroyed && !item.InInventory && !item.InWorld && item.Parent == null)
                    JournalBootstrap.Report("Returning enchantment material", new InvalidOperationException("Partial native removal left an inventory parent; refusing unsafe duplicate insertion."));
                return;
            }
            if (!SameWorld || actor == null || actor.HasBeenDestroyed || actor.Inventory != inventory)
            {
                JournalBootstrap.Report("Returning enchantment material", new InvalidOperationException("Original world or inventory no longer available; refusing cross-world insertion."));
                return;
            }
            if (SafeToReturn(actor, item)) inventory.ForceAdd(item);

            if (SameWorld && Detached(item)) GlobalFunctions.PlaceAtGoodLocation(item, new World.FindGoodLocationParams(actor.Position), false);
            if (Detached(item))
                JournalBootstrap.Report("Returning enchantment material", new InvalidOperationException("Native inventory and world restoration failed."));
        }

        internal void Restore()
        {
            ResetException reset = null;
            foreach (GameObject item in attempted)
            {
                try { RestoreOne(item); }
                catch (ResetException error) { if (reset == null) reset = error; }
                catch (Exception error) { JournalBootstrap.Report("Returning enchantment material", error); }
            }
            attempted.Clear();
            if (reset != null) throw reset;
        }

        internal void Consume()
        {
            // Destroy each reserved item independently; restore only surviving detached items after
            // failure.
            ResetException reset = null;
            // An accepted Destroy request leaves rollback ownership before the native object
            // disappears.
            for (int i = attempted.Count - 1; i >= 0; i--)
            {
                GameObject item = attempted[i];
                try
                {
                    if (SameWorld && Detached(item))
                    {
                        ulong id = item.ObjectId.Value;
                        item.Destroy();
                        attempted.RemoveAt(i);
                    }
                    else if (item != null && !item.HasBeenDestroyed)
                        JournalBootstrap.Report("Consuming committed enchantment material", new InvalidOperationException("A reserved object changed context after commit; refusing unsafe destruction."));
                }
                catch (ResetException error) { if (reset == null) reset = error; }
                catch (Exception error) { JournalBootstrap.Report("Consuming committed enchantment material", error); }
            }
            if (reset != null) throw reset;
        }
    }

    internal sealed class EnchantInventoryStaging
    {
        private readonly Sim actor;
        private readonly GameObject target;
        private bool pickupFaded;
        private bool started, placed, reserved, nativeCarry, moved, recoveringCarry;
        private bool returnAttempted, returning, emergencyAttempted;
        internal bool Moved { get { return moved; } }
        private Vector3 spot, facing;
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
        }

        private const string Swipe = "a2o_object_genericSwipe_x";
        private const string FloorPickup = "a_genericSwipe_pickUp_floor_x";

        private bool Gesture(bool pickup)
        {
            StateMachineClient graph = null;
            swipeReached = false;
            try
            {
                graph = StateMachineClient.Acquire(actor, "single_animation", AnimationPriority.kAPDefault);
                if (graph == null) return false;
                graph.SetActor("x", actor);
                graph.SetParameter("AnimationClip", pickup && target is ICarryableUseGenericSwipe ? FloorPickup : Swipe);
                if (pickup) graph.AddOneShotScriptEventHandler(101u, OnPickupReach);
                else graph.AddOneShotScriptEventHandler(101u, OnPlacementReach);
                graph.EnterState("x", "Enter");
                graph.RequestState(true, "x", "Animate");
                graph.RequestState(true, "x", "Enter");
                return swipeReached;
            }
            catch (ResetException) { throw; }
            catch (Exception error)
            {
                JournalBootstrap.ReportOnce("Playing enchant object handling", error);
                return false;
            }
            finally { if (graph != null) graph.Dispose(); }
        }

        private bool StandingReady
        {
            get { return actor.Posture != null && actor.Posture.Satisfies(CommodityKind.Standing, null); }
        }

        private bool CanAnimatePickup()
        {
            if (!EnchantMaterialReservation.SafeToReturn(actor, target) || !placed || !target.InWorld
                || actor.LotCurrent != target.LotCurrent || target.Parent != null) return false;
            Vector3 delta = target.Position - actor.Position;
            return delta.x * delta.x + delta.z * delta.z <= 4.01f
                && World.GetRoomId(target.Position) == World.GetRoomId(actor.Position)
                && StandingReady && actor.GetObjectInRightHand() == null
                && (!nativeCarry || actor.CarryStateMachine == null);
        }

        internal EnchantInventoryStaging(Sim actor, GameObject target)
        { this.actor = actor; this.target = target; }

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

        // Find a nearby floor spot in this room and check the object's real footprint.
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
                Vector3 candidate = World.SnapToFloor(origin + forward * (radius + i * 0.25f));
                Vector3 candidateFacing = forward;
                if (!GlobalFunctions.FindGoodLocationNearby(target, ref candidate, ref candidateFacing)) continue;
                LotLocation location = new LotLocation();
                if (World.GetLotLocation(candidate, ref location) != lot || World.GetRoomId(candidate) != World.GetRoomId(origin)) continue;
                Vector3 offset = candidate - origin;
                if (offset.x * offset.x + offset.z * offset.z > 4f || offset.x * forward.x + offset.z * forward.z <= 0.15f) continue;
                LotLocation standing = new LotLocation();
                if (World.GetLotLocation(origin, ref standing) != lot || standing.mLevel != location.mLevel) continue;
                if (!World.TestObjectPlacement(target.ObjectId, TestObjectPlacementBooleans.IgnoreDiscouragementFootprints, candidate, candidateFacing)) continue;
                point = candidate;
                direction = candidateFacing;
                return true;
            }
            return false;
        }

        private bool FindCastingSpace()
        {
            if (FindSpot(actor.Position, actor.ForwardVector, out spot, out facing)) return true;
            if (!Live || actor.RoutingComponent == null || actor.LotCurrent == null || actor.LotCurrent.IsWorldLot) return false;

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
                    if (!actor.RoutingComponent.DoRoute(route)) continue;
                    if (!Returned || actor.HasExitReason(ExitReason.Default) || actor.LotCurrent == null || actor.LotCurrent.LotId != lot) return false;
                    if (!actor.RouteTurnToFace(point)) continue;

                    if (FindSpot(actor.Position, actor.ForwardVector, out spot, out facing)) return true;
                }
            }
            return false;
        }

        internal bool TryStage()
        {
            if (!Returned) return false;
            if (actor.HasExitReason(ExitReason.Default)) return false;
            if (actor.SimDescription == null || !actor.SimDescription.TeenOrAbove) return false;
            if (!StandingReady) return false;
            if (actor.GetObjectInRightHand() != null || actor.CarryStateMachine != null) return false;
            if (target.UseCount > (target.IsActorUsingMe(actor) ? 1 : 0)) return false;
            if (target is ICarryDestroyOnPutDown || target is IStackingCarryable) return false;
            if (!FindCastingSpace()) return false;
            if (!Returned || actor.HasExitReason(ExitReason.Default)) return false;
            if (!StandingReady || actor.GetObjectInRightHand() != null || actor.CarryStateMachine != null) return false;
            if (target.UseCount > (target.IsActorUsingMe(actor) ? 1 : 0)) return false;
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
                if (!held || actor.HasExitReason(ExitReason.Default) || actor.GetObjectInRightHand() != target) return false;

                bool putDown = CarrySystem.PutDownOnSpot(actor, spot, facing, null, 0u);
                if (!putDown) return false;
                recoveringCarry = actor.CarryStateMachine != null;
            }
            else
            {
                if (!actor.RouteTurnToFace(spot)) return false;
                // The original leaves inventory at the reach event, not after
                // the whole gesture. A missing event aborts without a second clip.
                if (!Gesture(false) || !placed || actor.HasExitReason(ExitReason.Default))
                    return false;
            }
            if (!Live || target.InInventory || !target.InWorld || target.Parent != null || target.LotCurrent != actor.LotCurrent) return false;
            spot = target.Position;
            placed = true;

            if (target.UseCount > (target.IsActorUsingMe(actor) ? 1 : 0)) return false;
            if (!target.IsActorUsingMe(actor)) target.AddToUseList(actor);
            reserved = true;
            if (!OwnsPlacedTarget) return false;
            return true;
        }

        private void ReleaseReservation()
        {
            if (!reserved) return;
            reserved = false;
            if (Live && target.IsActorUsingMe(actor)) target.RemoveFromUseList(actor);
        }

        // Cancellation still plays pickup; simulator resets use recovery that cannot yield.
        internal bool Return(bool animate)
        {
            if (!started) return Returned;
            if (Returned) { ReleaseReservation(); return true; }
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
                // Ignore only player cancellation during pickup, preserving reset, route and posture
                // exits.
                bool cancelled = actor.HasExitReason(ExitReason.UserCanceled);
                try
                {
                    if (animate && cancelled) actor.RemoveExitReason(ExitReason.UserCanceled);
                    if (animate && CanAnimatePickup())
                    {
                        recoveringCarry = nativeCarry;
                        if (nativeCarry && target is ICarryable)
                        {
                            CarrySystem.PickUpWithoutRouting(actor, (ICarryable)target, true);
                        }
                        else if (nativeCarry && target is ICustomCarryable)
                        {
                            CarrySystem.PickUpWithoutRouting(actor, (ICustomCarryable)target, null, 0u);
                        }
                        else if (!nativeCarry)
                        {
                            // Generic collectibles have no native hand-carry contract.
                            // Fade at reach and transfer after the single swipe completes.
                            bool reached = Gesture(true);
                            if (!reached)
                            {
                                JournalBootstrap.ReportOnce("Enchant pickup did not reach its transfer event", new InvalidOperationException("Pickup graph completed or failed without script event 101."));
                            }
                            else if (Live && !Returned && target.InWorld && target.Parent == null && target.Position == spot
                                && EnchantMaterialReservation.SafeToReturn(actor, target))
                            {
                                actor.Inventory.TryToAdd(target);
                            }
                        }
                    }
                    else if (animate && placed)
                    {
                        JournalBootstrap.ReportOnce("Enchant pickup was blocked", new InvalidOperationException("Unsafe pickup position, posture, or occupied hand; original object will be restored."));
                    }
                    if (animate && actor.GetObjectInRightHand() == target && EnchantMaterialReservation.SafeToReturn(actor, target))
                    {
                        CarrySystem.PutInSimInventory(actor);
                    }
                }
                finally { if (animate && cancelled && Live) actor.AddExitReason(ExitReason.UserCanceled); }
            }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Picking up enchanted inventory object", error); }
            finally
            {
                try { if (!Returned) RestoreDirectly(); }
                finally
                {
                    returning = false;
                    if (target != null && !target.HasBeenDestroyed && pickupFaded) target.SetOpacity(1f, 0f);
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
            try
            {
                // Release only this item's interrupted carry graph, leaving any other held object
                // alone.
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
                bool restored = EnchantMaterialReservation.SafeToReturn(actor, target) && actor.Inventory.TryToAdd(target);
                target.SetOpacity(1f, 0f);
                if (!restored)
                {
                    if (!target.InWorld || !placed || recoveringCarry)
                    {
                        if (spot != Vector3.Invalid && World.TestObjectPlacement(target.ObjectId, TestObjectPlacementBooleans.IgnoreDiscouragementFootprints, spot, actor.ForwardVector))
                        {
                            target.SetPosition(spot); target.SetForward(actor.ForwardVector); target.AddToWorld();
                        }
                        else GlobalFunctions.PlaceAtGoodLocation(target, new World.FindGoodLocationParams(actor.Position), false);
                    }
                    if (target.InWorld) target.FadeIn(false);
                    JournalBootstrap.Report("Returning enchanted inventory object", new InvalidOperationException("Inventory refused original object; attempted safe world placement."));
                }
            }
            catch (ResetException) { throw; }
            catch (Exception error)
            {
                JournalBootstrap.ReportOnce("Restoring enchanted inventory object", error);
                if (Live && !target.InInventory && !target.InWorld && target.Parent == null)
                {
                    try
                    {
                        if (EnchantMaterialReservation.SafeToReturn(actor, target)) actor.Inventory.ForceAdd(target);
                        else GlobalFunctions.PlaceAtGoodLocation(target, new World.FindGoodLocationParams(actor.Position), false);
                    }
                    catch (ResetException) { throw; }
                    catch (Exception fallback) { JournalBootstrap.ReportOnce("Fallback placement of enchanted inventory object", fallback); }
                }
            }
        }
    }
}
