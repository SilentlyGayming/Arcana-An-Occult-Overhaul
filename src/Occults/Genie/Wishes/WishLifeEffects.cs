namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Reflection;
    using global::System.Collections.Generic;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Objects.Rewards;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;
    using global::Sims3.SimIFace.CAS;

    internal static class WishAging
    {
        internal static bool LoseDays(Sim sim, float days, bool nextStage)
        {
            SimDescription desc = sim.SimDescription;
            AgingState state = desc.AgingState;
            AgingManager manager = AgingManager.Singleton;
            if (manager == null || !manager.Enabled || state == null || state.IsAgingInProgress() || desc.IsPregnant) return false;
            if (!desc.Elder)
            {
                float remaining = manager.AgingYearsToSimDays(manager.GetCurrentAgingStageLength(desc) - desc.YearsSinceLastAgeTransition);
                if (nextStage || remaining < days)
                {
                    CASAgeGenderFlags oldAge = desc.Age;
                    manager.AgeTransitionWithoutCake(sim);
                    return desc.Age != oldAge || state.IsAgingInProgress() || sim.InteractionQueue.HasInteractionOfType(AgeUp.Singleton);
                }
            }
            state.ExtendAgingState(-days);
            return true;
        }

        [Persistable(false)] private static readonly List<WishYouthPayment> Pending = new List<WishYouthPayment>();

        internal static bool IsReserved(Sim first, Sim second)
        {
            foreach (WishYouthPayment payment in Pending)
                if (payment.Involves(first) || payment.Involves(second)) return true;
            return false;
        }

        internal static bool IsSponsor(Sim sim)
        {
            foreach (WishYouthPayment payment in Pending)
                if (payment.Mode != WishMode.Lamp && payment.Genie == sim) return true;
            return false;
        }

        internal static bool QueueYouth(Sim actor, Sim genie, Sim sim, WishMode mode, GenieLamp lamp)
        {
            if (!WishAgeDown.CanRun || sim.InteractionQueue == null || IsReserved(genie, sim) ||
                sim.InteractionQueue.HasInteractionOfType(AgeDown.Singleton)) return false;
            WishRecord record = WishState.Read(sim.SimDescription, false);
            if (record != null && record.YouthPending) return false;
            WishAgeDown job = WishAgeDown.Singleton.CreateInstance(sim, sim, new InteractionPriority(InteractionPriorityLevel.Aging), false, false) as WishAgeDown;
            if (job == null) return false;
            WishYouthPayment payment = new WishYouthPayment(job, actor, genie, sim, mode, lamp);
            job.Payment = payment;
            Pending.Add(payment);
            try
            {
                Sims3.Gameplay.Gameflow.Singleton.DisableSave(payment.Job, "Arcana.Genie.Wish.Dialog.Youth");
                if (sim.InteractionQueue.Add(job)) return true;
            }
            catch
            {
                Release(payment);
                throw;
            }
            Release(payment);
            return false;
        }

        internal static bool IsPending(WishYouthPayment payment) { return Pending.Contains(payment); }

        internal static void Release(WishYouthPayment payment)
        {
            if (Pending.Remove(payment))
                Sims3.Gameplay.Gameflow.Singleton.EnableSave(payment.Job);
        }

        internal static void Clear()
        {
            foreach (WishYouthPayment payment in Pending.ToArray()) Release(payment);
        }

        internal static void Tick()
        {
            foreach (WishYouthPayment payment in Pending.ToArray())
            {
                Sim sim = payment.Wisher;
                if (payment.Job.NativeExecuting || sim.CurrentInteraction == payment.Job) continue;
                if (sim.HasBeenDestroyed || sim.InteractionQueue == null || SimClock.CurrentTicks >= payment.Expires || !IsQueued(sim, payment.Job))
                    Release(payment);
            }
        }

        private static bool IsQueued(Sim sim, InteractionInstance job)
        {
            foreach (InteractionInstance queued in sim.InteractionQueue.InteractionList)
                if (queued == job) return true;
            return false;
        }

        internal static void Poll(Sim sim, WishRecord state)
        {
            if (!state.YouthPending) return;
            if (sim.SimDescription.YoungAdult)
            {
                state.YouthPending = false;
                SimDescription viewer = SimDescription.Find(state.YouthViewer);
                WishFeedback.Show(viewer == null || viewer.CreatedSim == null ? sim : viewer.CreatedSim, sim,
                    WishFeedback.SuccessKey(WishKind.Youth, false), sim.SimDescription.FirstName);
            }
            else if (!(sim.CurrentInteraction is WishAgeDown) && sim.InteractionQueue != null &&
                !sim.InteractionQueue.HasInteractionOfType(WishAgeDown.Singleton)) state.YouthPending = false;
        }
    }

    internal sealed class WishYouthPayment
    {
        internal readonly WishAgeDown Job;
        internal readonly Sim Actor, Genie, Wisher;
        internal readonly WishMode Mode;
        private readonly GenieLamp lamp;
        internal readonly long Expires;
        private readonly WishCommit commit;

        internal WishYouthPayment(WishAgeDown job, Sim actor, Sim genie, Sim wisher, WishMode mode, GenieLamp lamp)
        {
            Job = job; Actor = actor; Genie = genie; Wisher = wisher; Mode = mode; this.lamp = lamp;
            Expires = WishState.After(1f);
            commit = new WishCommit(Settle);
        }

        internal bool Involves(Sim sim) { return sim != null && (sim == Genie || sim == Wisher); }

        internal bool CanStart()
        {
            if (!WishAging.IsPending(this) || Actor.HasBeenDestroyed || Genie.HasBeenDestroyed || Wisher.HasBeenDestroyed || SimClock.CurrentTicks >= Expires) return false;
            if (Mode == WishMode.Lamp) return WishLamp.Lamp(Genie) == lamp && WishLamp.Allowed(Genie, Wisher);
            CastingRules rules = MagicCasters.ReadRules(Genie);
            GenieMagicSkill skill = GeniePower.Read(Genie.SimDescription, false);
            return skill != null && (Mode == WishMode.Guaranteed
                ? WishRules.GuaranteeAvailable(skill.Power, rules.LawOfTheLamp, skill.GuaranteeReady, SimClock.CurrentTicks)
                : WishRules.OrdinaryAvailable(skill.Power, skill.Capacity, skill.IsExhausted));
        }

        internal void Complete()
        {
            if (Wisher.SimDescription.YoungAdult) commit.EffectApplied();
        }

        private void Settle()
        {
            GenieMagicSkill skill = Mode == WishMode.Lamp ? null : GeniePower.Read(Genie.SimDescription, false);
            GenieWishes.Pay(Actor, Genie, Wisher, WishKind.Youth, Mode, lamp, skill, true);
            WishFeedback.Show(Actor, Wisher, WishFeedback.SuccessKey(WishKind.Youth, false), Wisher.SimDescription.FirstName);
            GenieWishes.AfterCommit(Actor, Genie, Wisher, WishKind.Youth, Mode, skill, true, false, string.Empty, 0);
        }
    }

    [Persistable]
    public sealed class WishAgeDown : Interaction<Sim, Sim>
    {
        internal static readonly InteractionDefinition Singleton = new Definition();
        [Persistable(false)] internal WishYouthPayment Payment;
        [Persistable(false)] private bool nativeExecuting;
        internal bool NativeExecuting { get { return nativeExecuting; } }
        private const BindingFlags InternalInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly MethodInfo NativeRun = typeof(AgeDown).GetMethod("RunNonPersistable", InternalInstance);
        private static readonly MethodInfo NativePrivacy = typeof(AgeDown).GetMethod("CheckForPrivacy", InternalInstance);
        private static readonly FieldInfo AgingActive = typeof(AgeDown).GetField("ActiveAgingInteraction", BindingFlags.Static | BindingFlags.NonPublic);
        private static readonly FieldInfo OriginalOutfit = typeof(AgingState).GetField("mOriginalOutfitKey", InternalInstance);
        internal static bool CanRun { get { return NativeRun != null && NativePrivacy != null && AgingActive != null && OriginalOutfit != null; } }

        protected override bool Run()
        {
            SimDescription sim = Actor.SimDescription;
            WishRecord legacy = WishState.Read(sim, false);
            if (Payment != null ? !Payment.CanStart() : legacy == null || !legacy.YouthPending) return false;
            if (!CanRun || sim.AgingState == null || sim.IsPregnant || sim.YoungAdult || Actor.BuffManager.HasTransformBuff()) return false;
            AgeDown native = AgeDown.Singleton.CreateInstance(Actor, Actor, GetPriority(), false, false) as AgeDown;
            if (native == null || !(bool)NativePrivacy.Invoke(native, null)) return false;
            while ((bool)AgingActive.GetValue(null))
            {
                if (Actor.HasExitReason(ExitReason.Default) || Payment != null && !Payment.CanStart()) return false;
                Simulator.Sleep(30);
            }
            if (Payment != null && !Payment.CanStart() || sim.IsPregnant || sim.YoungAdult || Actor.BuffManager.HasTransformBuff()) return false;
            if (Actor.InteractionQueue.HasInteractionOfType(AgeDown.Singleton)) return false;
            native.OriginalAge = sim.Age;
            native.NewAge = CASAgeGenderFlags.YoungAdult;
            native.OriginalSimOutfit = Actor.CurrentOutfit;
            OriginalOutfit.SetValue(sim.AgingState, native.OriginalSimOutfit.Key);
            bool legacySaveLock = Payment == null;
            if (legacySaveLock) Sims3.Gameplay.Gameflow.Singleton.DisableSave(this, "Arcana.Genie.Wish.Dialog.Youth");
            AgingActive.SetValue(null, true);
            nativeExecuting = true;
            bool nativeReturned = false;
            bool aged = false;
            try
            {
                aged = (bool)NativeRun.Invoke(native, null);
                nativeReturned = true;
                if (aged && sim.MidlifeCrisisManager != null) sim.MidlifeCrisisManager.ForceEndCrisis(true);
                return aged;
            }
            catch (TargetInvocationException error)
            {
                ResetException reset = error.InnerException as ResetException;
                if (reset != null) throw reset;
                throw;
            }
            finally
            {
                try
                {
                    try { if (nativeReturned && !aged) RemoveNativeFallback(); }
                    finally
                    {
                        if (Payment != null) Payment.Complete();
                        else if (legacy != null) WishAging.Poll(Actor, legacy);
                    }
                }
                finally
                {
                    try { native.Cleanup(); }
                    finally
                    {
                        nativeExecuting = false;
                        if (legacySaveLock) Sims3.Gameplay.Gameflow.Singleton.EnableSave(this);
                        else WishAging.Release(Payment);
                    }
                }
            }
        }

        private void RemoveNativeFallback()
        {
            foreach (InteractionInstance item in new List<InteractionInstance>(Actor.InteractionQueue.InteractionList))
            {
                AgeDown fallback = item as AgeDown;
                if (fallback != null && fallback.CallbackOnCompletion == null)
                    Actor.InteractionQueue.CancelInteraction(fallback, false);
            }
        }

        public override void Cleanup()
        {
            try { if (Payment != null && !nativeExecuting) WishAging.Release(Payment); }
            finally { base.Cleanup(); }
        }

        [Persistable, DoesntRequireTuning]
        public sealed class Definition : InteractionDefinition<Sim, Sim, WishAgeDown>
        {
            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            { return actor == target && actor.SimDescription.AgingState != null; }

            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair)
            { return JournalText.Get("Arcana.Genie.Wish.Dialog.Youth"); }
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::Sims3.Gameplay.Core;
    using global::System;
    using global::System.Reflection;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Objects;
    using global::Sims3.Gameplay.Scuba;
    using global::Sims3.Gameplay.Interfaces;
    using global::Sims3.Gameplay.Objects.Gardening;
    using global::Sims3.Gameplay.Services;
    using global::Sims3.Gameplay.Socializing;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;

    internal static class WishDeath
    {
        private static readonly FieldInfo normal = typeof(GrimReaperSituation.ReapSoul).GetField("Singleton");
        private static readonly FieldInfo diving = typeof(GrimReaperSituation.ReapSoulDiving).GetField("DivingSingleton");
        private static InteractionDefinition originalNormal, originalDiving;
        internal static void Install()
        {
            Install(normal, new WishReapSoul.Definition(), ref originalNormal);
            Install(diving, new WishReapSoulDiving.DivingDefinition(), ref originalDiving);
        }

        private static void Install(FieldInfo field, InteractionDefinition replacement, ref InteractionDefinition original)
        {
            if (field == null) throw new InvalidOperationException("Missing native reaping interaction.");
            InteractionDefinition current = field.GetValue(null) as InteractionDefinition;
            if (current == null || current.GetType().DeclaringType != field.DeclaringType) return;
            original = current;
            field.SetValue(null, replacement);
        }

        internal static void Restore()
        {
            if (normal != null && normal.GetValue(null) is WishReapSoul.Definition) normal.SetValue(null, originalNormal);
            if (diving != null && diving.GetValue(null) is WishReapSoulDiving.DivingDefinition) diving.SetValue(null, originalDiving);
            originalNormal = originalDiving = null;
        }
    }

    [Persistable]
    public sealed class WishReapSoul : GrimReaperSituation.ReapSoul
    {
        private bool rolled;
        private bool protectedEscape;
        private bool counted;
        private ulong charm;

        protected override bool Run()
        {
            WishRecord record = WishState.Read(Target.SimDescription, false);
            bool natural = Target.HasTrait(TraitNames.Unlucky) || Target.Inventory != null && Target.Inventory.Find<DeathFlower>() != null ||
                Target.SimDescription.DeathStyle == SimDescription.DeathType.Ranting && !Target.HasTrait(TraitNames.ThereAndBackAgain);
            if (natural || Target.SimDescription.DeathStyle == SimDescription.DeathType.OldAge) return base.Run();
            if (!rolled)
            {
                rolled = true;
                // A carried Second Chance spares the Sim outright, ahead of a wish's chance.
                EnchantmentRecord saved = EnchantmentEffects.SecondChance(Target);
                charm = saved == null ? 0UL : saved.Id;
                protectedEscape = saved != null || (record != null && record.CheatDeath && RandomUtil.RandomChance(WishRules.DeathChance(record.Escapes)));
            }
            if (!protectedEscape) return base.Run();
            if (!CreateGraveStone()) return false;
            mSMCDeath = mSituation.SMCDeath;
            mSMCDeath.SetActor("y", Target);
            mSMCDeath.SetActor("grave", mGrave);
            mSMCDeath.EnterState("y", "Enter");
            mSMCDeath.EnterState("x", "Enter");
            WishDeathNativeFields.MarkReaping(mSituation);
            PlaceGraveStone();
            mDeathProgress = DeathProgress.GravePlaced;
            Actor.RouteTurnToFace(Target.Position);
            mSMCDeath.RequestState(true, "x", "CreateTombstone");
            mSMCDeath.RequestState(true, "x", "ReaperPointAtGrave");
            mSMCDeath.RequestState(false, "x", "ReaperFloating");
            mGhostPosition = GetPositionForGhost(Target, mGrave);
            Target.SetPosition(mGhostPosition);
            mGrave.GhostSetup(Target, false);
            Target.SetHiddenFlags(HiddenFlags.Nothing); Target.FadeIn();
            string name = Localization.LocalizeString(Target.IsFemale, "Gameplay/Actors/Sim/ReapSoul:InteractionName");
            BeginSocialInteraction(new SocialInteractionB.DefinitionDeathInteraction(name, false), true, 1.25f, false);
            mDeathProgress = DeathProgress.UnluckyStarted;
            mSMCDeath.AddOneShotScriptEventHandler(101u, RestoreLife);
            mSMCDeath.RequestState(false, "x", "Unlucky");
            mSMCDeath.RequestState(true, "y", "Unlucky");
            mSMCDeath.RequestState(false, "x", "Exit");
            mSMCDeath.RequestState(true, "y", "Exit");
            GrimReaperPostSequenceCleanup();
            if (mDeathProgress == DeathProgress.UnluckyPostEvent) mDeathProgress = DeathProgress.Complete;
            return true;
        }

        private void RestoreLife(StateMachineClient sender, IEvent e)
        {
            if (mDeathProgress != DeathProgress.UnluckyStarted) return;
            mGrave.GhostToSim(Target, false, false);
            Actor.ClearSynchronizationData();
            mGrave.FadeOut(false, true);
            Target.SimDescription.IsNeverSelectable = false;
            Target.SimDescription.ShowSocialsOnSim = true;
            Target.Autonomy.DecrementAutonomyDisabled();
            mDeathProgress = DeathProgress.UnluckyPostEvent;
            CountEscape();
        }

        private void CountEscape()
        {
            if (counted || !protectedEscape || Target.SimDescription.DeathStyle != SimDescription.DeathType.None) return;
            counted = true;
            if (charm != 0UL) { EnchantmentEffects.SpendSecondChance(Target, FairyEnchantments.Find(charm)); return; }
            WishRecord record = WishState.Read(Target.SimDescription, false);
            if (record != null) record.Escapes++;
            SpellKnowledge.Notify(Target, "Arcana.Genie.Wishes.DeathEscaped", Target.SimDescription.FirstName);
        }

        public override void Cleanup()
        {
            try { base.Cleanup(); }
            finally { CountEscape(); }
        }

        [DoesntRequireTuning]
        public sealed class Definition : InteractionDefinition<Sim, Sim, WishReapSoul>, Sims3.Gameplay.Controllers.IUsableDuringFire
        {
            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            { return actor.Service is GrimReaper && target.SimDescription.DeathStyle != SimDescription.DeathType.None; }
            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair)
            { return Localization.LocalizeString(target.IsFemale, "Gameplay/Actors/Sim/ReapSoul:InteractionName"); }
        }
    }
    internal static class WishDeathNativeFields
    {
        private static readonly FieldInfo First = typeof(GrimReaperSituation).GetField("mIsFirstSim", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo ScubaJig = typeof(GrimReaperSituation).GetField("mScubaDeathJig", BindingFlags.Instance | BindingFlags.NonPublic);
        internal static void MarkReaping(GrimReaperSituation situation)
        { if (First != null) First.SetValue(situation, false); }
        internal static SocialJig Jig(GrimReaperSituation situation)
        { return ScubaJig == null ? null : ScubaJig.GetValue(situation) as SocialJig; }
    }

    [Persistable]
    public sealed class WishReapSoulDiving : GrimReaperSituation.ReapSoulDiving
    {
        private bool rolled;
        private bool protectedEscape;
        private bool counted;
        private ulong charm;
        protected override bool Run()
        {
            WishRecord record = WishState.Read(Target.SimDescription, false);
            if (Target.Inventory != null && Target.Inventory.Find<DeathFlower>() != null ||
                Target.SimDescription.DeathStyle == SimDescription.DeathType.OldAge) return base.Run();
            if (!rolled)
            {
                rolled = true;
                EnchantmentRecord saved = EnchantmentEffects.SecondChance(Target);
                charm = saved == null ? 0UL : saved.Id;
                protectedEscape = saved != null || (record != null && record.CheatDeath && RandomUtil.RandomChance(WishRules.DeathChance(record.Escapes)));
            }
            if (!protectedEscape) return base.Run();
            GrimReaperSituation situation = ServiceSituation.FindServiceSituationInvolving(Actor) as GrimReaperSituation;
            SocialJig jig = situation == null ? null : WishDeathNativeFields.Jig(situation);
            if (jig == null) return base.Run();
            Type linkedType = typeof(GrimReaperSituation).GetNestedType("BeReapedDiving", BindingFlags.NonPublic);
            FieldInfo field = linkedType == null ? null : linkedType.GetField("Singleton");
            FieldInfo flowerFlag = linkedType == null ? null : linkedType.GetField("mHadDeathFlower");
            InteractionDefinition native = field == null ? null : field.GetValue(null) as InteractionDefinition;
            if (native == null || flowerFlag == null) return base.Run();
            InteractionInstance linked = native.CreateInstance(Actor, Target, new InteractionPriority(InteractionPriorityLevel.MaxDeath, 0f), false, false);
            if (linked == null) return base.Run();
            if (!CreateGraveStone()) return false;
            WishDeathNativeFields.MarkReaping(situation);
            mSMCDeath = mSituation.SMCDeath;
            mSMCDeath.SetActor("y", Target); mSMCDeath.SetActor("grave", mGrave);
            mSMCDeath.EnterState("y", "Enter"); mSMCDeath.EnterState("x", "Enter");
            ScubaDiving posture = Target.Posture as ScubaDiving;
            if (posture != null) posture.StopBubbleEffects();
            Target.FadeOut(false, false, 2f);
            PlaceGraveStone(); mDeathProgress = DeathProgress.GravePlaced;
            mSMCDeath.RequestState(true, "x", "CreateTombstone");
            mSMCDeath.RequestState(false, "x", "ReaperFloating");
            mGhostPosition = jig.GetPositionOfSlot(SocialJigTwoPerson.RoutingSlots.SimB);
            mGhostForward = jig.GetForwardOfSlot(SocialJigTwoPerson.RoutingSlots.SimB);
            mSMCDeath.AddOneShotScriptEventHandler(101u, EventCallbackSimToGhostEffectNoFadeOut);
            mSMCDeath.AddOneShotScriptEventHandler(102u, EventCallbackFadeBodyFromPose);
            bool shark = Target.SimDescription.DeathStyle == SimDescription.DeathType.Shark;
            mSMCDeath.RequestState(true, "y", shark ? "PoseShark" : "PoseDrown");
            mSMCDeath.RequestState(true, "y", shark ? "SharkToFloat" : "DrownToFloat");
            mSMCDeath.RequestState(false, "y", "GhostFloating");
            LinkedInteractionInstance = linked;
            flowerFlag.SetValue(linked, true);
            Target.AddExitReason(ExitReason.HigherPriorityNext);
            Target.InteractionQueue.AddNext(linked);
            StartSync(true, true, null, 0f, false);
            mDeathProgress = DeathProgress.UnluckyStarted;
            mSMCDeath.AddOneShotScriptEventHandler(101u, RestoreLife);
            mSMCDeath.RequestState(false, "x", "DeathFlower"); mSMCDeath.RequestState(true, "y", "DeathFlower");
            mSMCDeath.RequestState(false, "x", "Exit"); mSMCDeath.RequestState(true, "y", "Exit");
            FinishLinkedInteraction(true);
            if (mDeathProgress == DeathProgress.UnluckyPostEvent) mDeathProgress = DeathProgress.Complete;
            return true;
        }
        private void RestoreLife(StateMachineClient sender, IEvent e)
        {
            if (mDeathProgress != DeathProgress.UnluckyStarted) return;
            mGrave.GhostToSim(Target, false, false); Actor.ClearSynchronizationData();
            mGrave.FadeOut(false, true);
            Target.SimDescription.IsNeverSelectable = false; Target.SimDescription.ShowSocialsOnSim = true;
            Target.Autonomy.DecrementAutonomyDisabled(); Target.FadeOut(false, false, 0.4f);
            mDeathProgress = DeathProgress.UnluckyPostEvent; CountEscape();
        }
        private void CountEscape()
        {
            if (counted || !protectedEscape || Target.SimDescription.DeathStyle != SimDescription.DeathType.None) return;
            counted = true;
            if (charm != 0UL) { EnchantmentEffects.SpendSecondChance(Target, FairyEnchantments.Find(charm)); return; }
            WishRecord record = WishState.Read(Target.SimDescription, false);
            if (record != null) record.Escapes++;
            SpellKnowledge.Notify(Target, "Arcana.Genie.Wishes.DeathEscaped", Target.SimDescription.FirstName);
        }
        public override void Cleanup() { try { base.Cleanup(); } finally { CountEscape(); } }
        [DoesntRequireTuning]
        public sealed class DivingDefinition : InteractionDefinition<Sim, Sim, WishReapSoulDiving>, Sims3.Gameplay.Controllers.IUsableDuringFire, IScubaDivingInteractionDefinition
        {
            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            { return actor.Service is GrimReaper && target.SimDescription.DeathStyle != SimDescription.DeathType.None; }
        }
    }

}

namespace SupernaturalExpanded.Journal
{
    using global::System.Collections.Generic;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.EventSystem;
    using global::Sims3.UI;
    using global::Sims3.Gameplay.Socializing;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;

    internal enum FateOutcome { DeathsDue, ThingYouLoveMost, ForgottenLove, ChainsOfOld, FortunesDebt, Misfortune, SlapOnTheWrist }

    internal static class WishFate
    {
        internal static FateOutcome Select(float draw)
        {
            if (draw < 1f) return FateOutcome.DeathsDue;
            if (draw < 3f) return FateOutcome.ThingYouLoveMost;
            if (draw < 10f) return FateOutcome.ForgottenLove;
            if (draw < 25f) return FateOutcome.ChainsOfOld;
            if (draw < 45f) return FateOutcome.FortunesDebt;
            if (draw < 70f) return FateOutcome.Misfortune;
            return FateOutcome.SlapOnTheWrist;
        }

        internal static string Key(FateOutcome outcome)
        {
            switch (outcome)
            {
                case FateOutcome.DeathsDue: return "Arcana.Genie.Fate.DeathsDue";
                case FateOutcome.ThingYouLoveMost: return "Arcana.Genie.Fate.ThingYouLoveMost";
                case FateOutcome.ForgottenLove: return "Arcana.Genie.Fate.ForgottenLove";
                case FateOutcome.ChainsOfOld: return "Arcana.Genie.Fate.ChainsOfOld";
                case FateOutcome.FortunesDebt: return "Arcana.Genie.Fate.FortunesDebt";
                case FateOutcome.Misfortune: return "Arcana.Genie.Fate.FatesMisfortune";
                default: return "Arcana.Genie.Fate.SlapOnTheWrist";
            }
        }

        internal static bool Apply(Sim genie, FateOutcome outcome)
        {
            SimDescription desc = genie.SimDescription;
            SimDescription subject = desc;
            switch (outcome)
            {
                case FateOutcome.DeathsDue:
                    return RequestDeath(genie, genie);
                case FateOutcome.ThingYouLoveMost:
                    Relationship strongest = Strongest(desc);
                    if (strongest == null) return false;
                    subject = strongest.GetOtherSimDescription(desc);
                    if (subject.CreatedSim == null)
                    {
                        WishRecord pending = WishState.Read(desc, true);
                        if (pending == null || pending.FateVictim != 0) return false;
                        pending.FateVictim = subject.SimDescriptionId;
                        return true;
                    }
                    return RequestDeath(genie, subject.CreatedSim);
                case FateOutcome.ForgottenLove:
                    Relationship forgotten = Strongest(desc);
                    if (forgotten == null) return false;
                    subject = forgotten.GetOtherSimDescription(desc);
                    WishConsequences.RemoveRomance(desc, subject, forgotten, 0f);
                    break;
                case FateOutcome.ChainsOfOld:
                    WishRecord state = WishState.Read(desc, true);
                    if (state == null) return false;
                    state.FateSealEnds = WishState.After(CastingRules.ChainsHours);
                    GenieOutcomeBuffs.Give(genie, "Chains", CastingRules.ChainsHours);
                    break;
                case FateOutcome.FortunesDebt:
                    Household household = desc.Household;
                    if (household == null) return false;
                    household.ModifyFamilyFunds(-(int)(household.FamilyFunds * CastingRules.DebtShare));
                    break;
                case FateOutcome.Misfortune:
                    GenieWishes.GiveMoodlet(genie, BuffNames.FeelingUnlucky, CastingRules.MisfortuneHours);
                    break;
            }
            WishFeedback.Show(genie, subject.CreatedSim, Key(outcome), desc.FirstName, subject.FirstName);
            JournalBootstrap.RefreshMeter();
            return true;
        }

        private static bool RequestDeath(Sim genie, Sim victim)
        {
            if (victim == null || victim.HasBeenDestroyed || victim.SimDescription.IsDead || !victim.CanBeKilled() ||
                victim.InteractionQueue == null || victim.InteractionQueue.HasInteractionOfType(Sims3.Gameplay.Objects.Urnstone.KillSim.Singleton)) return false;
            WishRecord marker = WishState.Read(victim.SimDescription, true);
            if (marker == null || marker.FateDeathUntil > SimClock.CurrentTicks) return false;
            marker.FateDeathIssuer = genie.SimDescription.SimDescriptionId;
            marker.FateDeathVisible = genie.IsSelectable;
            marker.FateDeathUntil = WishState.After(4f);
            if (victim.Kill(SimDescription.DeathType.Electrocution)) return true;
            marker.FateDeathUntil = 0;
            return false;
        }

        internal static ListenerAction OnDeath(Event e)
        {
            SimDescriptionEvent death = e as SimDescriptionEvent;
            if (death == null || death.SimDescription == null) return ListenerAction.Keep;
            SimDescription victim = death.SimDescription;
            WishRecord marker = WishState.Read(victim, false);
            if (marker == null || marker.FateDeathUntil <= SimClock.CurrentTicks ||
                victim.DeathStyle != SimDescription.DeathType.Electrocution) return ListenerAction.Keep;
            marker.FateDeathUntil = 0;
            if (!marker.FateDeathVisible) return ListenerAction.Keep;
            SimDescription genie = SimDescription.Find(marker.FateDeathIssuer);
            bool self = victim.SimDescriptionId == marker.FateDeathIssuer;
            if (genie == null && !self) return ListenerAction.Keep;
            string key = Key(self ? FateOutcome.DeathsDue : FateOutcome.ThingYouLoveMost);
            string text = JournalText.Format(key, self ? victim.FirstName : genie.FirstName, victim.FirstName);
            Sim portrait = victim.CreatedSim;
            StyledNotification.Show(new StyledNotification.Format(text, ObjectGuid.InvalidObjectGuid,
                portrait == null || portrait.HasBeenDestroyed ? ObjectGuid.InvalidObjectGuid : portrait.ObjectId,
                StyledNotification.NotificationStyle.kGameMessagePositive));
            return ListenerAction.Keep;
        }

        private static Relationship Strongest(SimDescription genie)
        {
            IEnumerable<Relationship> relationships = Relationship.Get(genie);
            if (relationships == null) return null;
            Relationship strongest = null;
            ulong bestId = ulong.MaxValue;
            foreach (Relationship relationship in relationships)
            {
                SimDescription other = relationship.GetOtherSimDescription(genie);
                if (other == null || other == genie || !other.IsHuman || other.IsDead || !other.IsValidDescription) continue;
                bool partner = genie.Partner == other;
                bool bestPartner = strongest != null && genie.Partner == strongest.GetOtherSimDescription(genie);
                if (strongest == null || partner && !bestPartner || partner == bestPartner &&
                    (relationship.LTR.Liking > strongest.LTR.Liking ||
                    relationship.LTR.Liking == strongest.LTR.Liking && other.SimDescriptionId < bestId))
                {
                    strongest = relationship;
                    bestId = other.SimDescriptionId;
                }
            }
            return strongest;
        }

        internal static void Update(Sim genie, WishRecord state)
        {
            long now = SimClock.CurrentTicks;
            if (state.FateDeathUntil > now && state.FateDeathUntil - now < SimClock.ConvertToTicks(3.9f, TimeUnit.Hours) &&
                !genie.SimDescription.IsDead && genie.SimDescription.DeathStyle == SimDescription.DeathType.None &&
                genie.DeathReactionBroadcast == null && genie.InteractionQueue != null &&
                !genie.InteractionQueue.HasInteractionOfType(Sims3.Gameplay.Objects.Urnstone.KillSim.Singleton))
                state.FateDeathUntil = 0;
            if (state.FateSealEnds > now)
            {
                BuffNames chains = WishBuffs.Id("Chains");
                if (!genie.BuffManager.HasElement(chains))
                    GenieOutcomeBuffs.Give(genie, "Chains", SimClock.ConvertFromTicks(state.FateSealEnds - SimClock.CurrentTicks, TimeUnit.Hours));
            }
            if (state.FateVictim == 0) return;
            SimDescription victim = SimDescription.Find(state.FateVictim);
            if (victim == null || victim.CreatedSim == null && !victim.IsDead) return;
            state.FateVictim = 0;
            if (!victim.IsDead) RequestDeath(genie, victim.CreatedSim);
        }
    }
}
