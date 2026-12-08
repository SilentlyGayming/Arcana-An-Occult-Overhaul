namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections;
    using global::System.Reflection;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.CelebritySystem;
    using global::Sims3.Gameplay.EventSystem;
    using global::Sims3.Gameplay.Socializing;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace.Enums;
    using global::Sims3.UI.Hud;
    using global::Sims3.UI.Controller;
    using global::Sims3.SimIFace;

    internal static class WishConsequences
    {
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly FieldInfo NativeLove = typeof(Relationship).GetField("mIsGenieWishRelationship", PrivateInstance);
        private static readonly FieldInfo Scandals = typeof(CelebrityManager).GetField("mDisgracefulActionQueue", PrivateInstance);

        internal static bool CanStartLove(Sim wisher, Sim other)
        {
            WishRecord own = WishState.Read(wisher.SimDescription, false);
            WishRecord theirs = WishState.Read(other.SimDescription, false);
            return (own == null || own.LoveRevealAt == 0) &&
                (theirs == null || theirs.TemporaryLoveTarget != wisher.SimDescription.SimDescriptionId);
        }

        internal static bool Love(Sim wisher, Sim other, bool succeeds, WishCommit commit)
        {
            Relationship relationship = Relationship.Get(wisher, other, false);
            if (relationship == null) return false;
            if (!succeeds)
            {
                WishRecord record = WishState.Read(wisher.SimDescription, true);
                if (record == null || NativeLove == null || !CanStartLove(wisher, other)) return false;
                record.TemporaryLoveHadNativeFlag = (bool)NativeLove.GetValue(relationship);
                relationship.GenieWishForLove();
                if (!relationship.AreRomantic()) return false;
                record.TemporaryLoveTarget = other.SimDescription.SimDescriptionId;
                record.ScheduleLoveReveal(WishState.After(24f));
            }
            else
                relationship.GenieWishForLove();
            commit.EffectApplied();
            GenieWishes.GiveMoodlet(wisher, BuffNames.WishForLove, 24f);
            GenieWishes.GiveMoodlet(other, BuffNames.WishForLove, 24f);
            EventTracker.SendEvent(EventTypeId.kWishForLove, wisher, other);
            return true;
        }

        internal static bool EndLove(Sim wisher, WishRecord state)
        {
            if (state.TemporaryLoveTarget == 0) return true;
            SimDescription other = SimDescription.Find(state.TemporaryLoveTarget);
            if (other == null) return false;
            Relationship relationship = Relationship.Get(wisher.SimDescription, other, false);
            if (relationship != null && !other.IsDead)
            {
                RemoveRomance(wisher.SimDescription, other, relationship, -100f);
                if (NativeLove != null) NativeLove.SetValue(relationship, state.TemporaryLoveHadNativeFlag);
            }
            state.TemporaryLoveTarget = 0;
            return true;
        }

        internal static void RemoveRomance(SimDescription left, SimDescription right, Relationship relationship, float liking)
        {
            if (relationship.AreRomantic() || left.Partner == right || right.Partner == left)
            {
                SocialCallback.BreakUpDescriptionsShared(left, right);
                relationship.ForceChangeState(liking < 0f ? LongTermRelationshipTypes.Enemy : LongTermRelationshipTypes.Acquaintance);
                if (NativeLove != null) NativeLove.SetValue(relationship, false);
            }
            relationship.LTR.SetLiking(liking);
        }

        internal static bool World(Sim sim, bool success, WishCommit commit)
        {
            WishRecord state = WishState.Read(sim.SimDescription, true);
            if (state == null || state.WorldEnds > 0) return false;
            bool misery = sim.HasTrait(TraitNames.Evil) == success;
            TraitNames trait = WorldTrait(misery);
            state.WorldOwnsTrait = !sim.HasTrait(trait);
            if (state.WorldOwnsTrait) sim.TraitManager.AddHiddenElement(trait);
            if (!sim.HasTrait(trait))
            {
                state.WorldOwnsTrait = false;
                return false;
            }
            state.WorldKind = (misery ? 2 : 1) + (success ? 0 : 2);
            state.WorldEnds = WishState.After(72f);
            commit.EffectApplied();
            UpdateWorld(sim, state, SimClock.CurrentTicks);
            if (success)
            {
                ActiveTopic.AddToSim(sim, "TalkAboutWorldPeaceMisery");
                EventTracker.SendEvent(misery ? EventTypeId.kWishForWorldMisery : EventTypeId.kWishForWorldPeace, sim);
            }
            return true;
        }

        private static TraitNames WorldTrait(bool misery)
        { return misery ? TraitNames.WishedWorldMisery : TraitNames.WishedWorldPeace; }

        internal static void UpdateWorld(Sim sim, WishRecord state, long now)
        {
            if (state.WorldEnds <= 0 || state.WorldKind < 1 || state.WorldKind > 4) return;
            bool misery = state.WorldKind % 2 == 0;
            bool success = state.WorldKind <= 2;
            BuffNames native = misery ? BuffNames.WishForWorldMisery : BuffNames.WishForWorldPeace;
            string privateName = misery ? "MiseryTurnedSour" : "PeaceTurnedSour";
            BuffNames display = success ? native : WishBuffs.Id(privateName);
            if (state.WorldEnds <= now)
            {
                if (state.WorldOwnsTrait) sim.TraitManager.RemoveElement(WorldTrait(misery));
                sim.BuffManager.RemoveElement(display);
                state.WorldEnds = 0;
                state.WorldKind = 0;
                state.WorldOwnsTrait = false;
                return;
            }
            if (!success && state.WorldOwnsTrait) sim.BuffManager.RemoveElement(native);
            float remaining = SimClock.ConvertFromTicks(state.WorldEnds - now, TimeUnit.Hours);
            if (!sim.BuffManager.HasElement(display))
            {
                if (success) GenieWishes.GiveMoodlet(sim, native, remaining);
                else GenieOutcomeBuffs.Give(sim, privateName, remaining);
            }
            BuffInstance active = sim.BuffManager.GetElement(display);
            if (active != null && active.TimeoutCount > remaining * 60f + 1f)
                active.TimeoutCount = remaining * 60f;
        }

        internal static bool Accuse(Sim sim)
        {
            if (Scandals == null) return false;
            DisgracefulActionEvent allegation = new DisgracefulActionEvent(EventTypeId.kSimCommittedDisgracefulAction, sim, DisgracefulActionType.FalselyAccused);
            EventTracker.SendEvent(allegation);
            IList queued = Scandals.GetValue(sim.CelebrityManager) as IList;
            return queued != null && queued.Contains(allegation);
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::Sims3.Gameplay.CAS;
    using global::System;
    using global::System.Collections.Generic;
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Services;
    using global::Sims3.Gameplay.Situations;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;

    [Persistable]
    internal sealed class WishRepoRequest
    {
        internal Lot Home;
        internal GameObject Target;
        internal long Deadline;
    }

    internal static class WishRepossession
    {
        [PersistableStatic] internal static List<WishRepoRequest> sRequests;
        internal static bool Request(Sim wisher)
        {
            Lot home = wisher.LotHome;
            Repoman service = Repoman.Instance;
            if (home == null || home.Household != wisher.Household || service == null) return false;
            if (service.IsServiceRequested(home) || service.IsAnySimAssignedToLot(home)) return false;
            if (sRequests == null) sRequests = new List<WishRepoRequest>();
            foreach (WishRepoRequest existing in sRequests) if (existing.Home == home) return false;
            GameObject item = RepomanSituation.FindObjectToRepossess(home, 1000, new GetRepoCandidatesFunctor(new List<GameObject>()));
            if (item == null) return false;
            WishRepoRequest request = new WishRepoRequest();
            request.Home = home; request.Target = item; request.Deadline = WishState.After(24f);
            sRequests.Add(request);
            try { service.MakeServiceRequest(home, true, wisher.ObjectId, true); }
            catch { sRequests.Remove(request); throw; }
            return true;
        }

        internal static void Tick()
        {
            if (sRequests == null || sRequests.Count == 0 || Repoman.Instance == null) return;
            foreach (WishRepoRequest request in new List<WishRepoRequest>(sRequests))
            {
                if (request.Home == null || request.Home.Household == null) { sRequests.Remove(request); continue; }
                Sim worker = Repoman.Instance.GetSimActiveOnLot(request.Home);
                RepomanSituation situation = worker == null ? null : ServiceSituation.FindServiceSituationInvolving(worker) as RepomanSituation;
                if (situation != null)
                {
                    situation.SetState(new WishRepoArrival(situation, request.Target));
                    sRequests.Remove(request);
                }
                else if (SimClock.CurrentTicks >= request.Deadline)
                {
                    Repoman.Instance.MakeServiceRequest(request.Home, false, ObjectGuid.InvalidObjectGuid);
                    sRequests.Remove(request);
                    JournalBootstrap.ReportOnce("Wish Repoman could not be assigned", new InvalidOperationException("The native service did not supply a Repoman within 24 Sim hours."));
                }
            }
        }
        internal static void ResetSaved() { sRequests = null; }
    }

    [Persistable]
    public sealed class WishRepoArrival : ChildSituation<RepomanSituation>
    {
        private GameObject item;
        public WishRepoArrival() { }
        public WishRepoArrival(RepomanSituation parent, GameObject target) : base(parent) { item = target; }
        public override void Init(RepomanSituation parent)
        {
            if (item == null || item.HasBeenDestroyed || !item.CanBeRepossessed(true)) { parent.SetToLeave(); return; }
            parent.OnServiceStarting();
            parent.Worker.SetHiddenFlags(HiddenFlags.Nothing);
            parent.Worker.FadeIn();
            ForceSituationSpecificInteraction(parent.Lot, parent.Worker, ServiceSituation.WalkToLot<RepomanSituation, RepomanSituation.InitialRepomanNotifications>.DoWalkToLot.Singleton,
                null, Arrived, Failed);
        }
        private void Arrived(Sim worker, float value)
        {
            if (item == null || item.HasBeenDestroyed || item.LotCurrent != Parent.Lot || !item.CanBeRepossessed(true)) { Parent.SetToLeave(); return; }
            DebtFreeRepossess interaction = ForceSituationSpecificInteraction(item, worker, DebtFreeRepossess.Singleton,
                null, Finished, Failed) as DebtFreeRepossess;
            if (interaction == null) { Parent.SetToLeave(); return; }
            interaction.RepomanSituation = Parent;
        }
        private void Finished(Sim worker, float value) { Parent.SetToLeave(); }
        private void Failed(Sim worker, float value) { Parent.SetToLeave(); }
    }

    public sealed class DebtFreeRepossess : RepomanSituation.Repossess
    {
        public static readonly InteractionDefinition Singleton = new Definition();
        protected override bool RouteToRepossess()
        { return RepomanSituation != null && (RepomanSituation.RouteRepomanToObject(Target) || RepomanSituation.TeleportRepomanToObject(Target)); }
        protected override bool Run()
        {
            Household household = Target.LotCurrent == null ? null : Target.LotCurrent.Household;
            if (household == null) return false;
            bool inWorld = Target.InWorld;
            int debt = household.DelinquentFunds;
            int value = Target.Value;
            Sims3.Gameplay.Gameflow.Singleton.DisableSave(this, "Gameplay/Services/Repoman:ServiceType");
            try { return base.Run(); }
            finally
            {
                try
                {
                    if (inWorld && !Target.InWorld && household.ComeAndSeeOutOfWorldObjects.Contains(Target))
                        household.DelinquentFunds += WishRules.RepossessionCredit(debt, household.DelinquentFunds, value);
                }
                finally { Sims3.Gameplay.Gameflow.Singleton.EnableSave(this); }
            }
        }
        [DoesntRequireTuning]
        public sealed class Definition : InteractionDefinition<Sim, GameObject, DebtFreeRepossess>
        {
            protected override bool Test(Sim actor, GameObject target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            { return target != null && target.CanBeRepossessed(true); }
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::Sims3.UI.Hud;
    using global::Sims3.UI.Controller;
    using global::System;
    using global::System.Collections.Generic;
    using global::Sims3.Gameplay;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Objects.Rewards;
    using global::Sims3.Gameplay.Opportunities;
    using global::Sims3.Gameplay.Socializing;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;

    [Persistable]
    internal sealed class LampHandoff
    {
        internal GenieLamp Lamp;
        internal ulong PreviousHousehold;
        internal long ReturnQueuedAt;
        internal ulong ReceiverId;
    }

    internal static class WishLamp
    {
        [PersistableStatic] internal static List<LampHandoff> sHandoffs;
        private static readonly OpportunityNames[] FreedomSteps = {
            OpportunityNames.EP6_ReleaseGenie_FreezeLamp, OpportunityNames.EP6_ReleaseGenie_HeatLamp,
            OpportunityNames.EP6_ReleaseGenie_TakeUnderground, OpportunityNames.EP6_ReleaseGenie_SummonGenie };

        internal static GenieLamp Lamp(Sim genie)
        {
            OccultGenie occult = genie == null || genie.OccultManager == null ? null : genie.OccultManager.GetOccultType(OccultTypes.Genie) as OccultGenie;
            GenieLamp lamp = occult == null ? null : occult.LampOfGenie;
            return lamp == null || lamp.HasBeenDestroyed || lamp.mGenieDescription != genie.SimDescription ? null : lamp;
        }

        internal static bool Allowed(Sim genie, Sim wisher)
        {
            bool onCooldown;
            return Allowed(genie, wisher, out onCooldown);
        }

        internal static bool Allowed(Sim genie, Sim wisher, out bool onCooldown)
        {
            onCooldown = false;
            GenieLamp lamp = Lamp(genie);
            if (lamp == null || wisher == null || wisher == genie || wisher.SimDescription == null || !wisher.SimDescription.IsHuman || !WishEffects.CanReceive(wisher) ||
                genie.SimDescription.Household == Household.ActiveHousehold || genie.IsSelectable) return false;
            if (sHandoffs != null) foreach (LampHandoff handoff in sHandoffs) if (handoff.Lamp == lamp) return false;
            OccultGenie occult = genie.OccultManager.GetOccultType(OccultTypes.Genie) as OccultGenie;
            if (!occult.IsTiedToLamp || occult.Summoner != wisher || lamp.mRemainingWishes <= 0) return false;
            onCooldown = lamp.GenieCanMakeWishAlarm != AlarmHandle.kInvalidHandle;
            return !onCooldown;
        }

        internal static bool CanFree(Sim genie, Sim wisher)
        {
            if (!Allowed(genie, wisher) || !wisher.SimDescription.TeenOrAbove || wisher.OpportunityManager == null ||
                wisher.SimDescription.IsEP11Bot && !wisher.HasTrait(TraitNames.SentienceChip)) return false;
            foreach (OpportunityNames step in FreedomSteps) if (wisher.OpportunityManager.HasOpportunity(step)) return false;
            Relationship rel = Relationship.Get(wisher, genie, false);
            return rel != null && rel.CurrentLTR >= LongTermRelationshipTypes.GoodFriend;
        }

        internal static void Commit(GenieLamp lamp, Sim genie, Sim wisher, WishKind kind, bool success)
        {
            int delta = kind == WishKind.MoreWishes ? WishRules.MoreWishesDelta(success, success && RandomUtil.RandomChance(5f)) : -1;
            try
            {
                if (kind == WishKind.FreeGenie && !success)
                {
                    lamp.mRemainingWishes = Math.Max(0, lamp.mRemainingWishes + delta);
                }
                else
                    lamp.AdjustRemainingWishes(wisher, genie, delta);
            }
            finally
            {
                if (!lamp.HasBeenDestroyed && lamp.GenieCanMakeWishAlarm == AlarmHandle.kInvalidHandle)
                {
                    DaysOfTheWeek day = SimClock.DayAfter(SimClock.CurrentDayOfWeek);
                    long ticks = SimClock.GetTicksToNext(day) + SimClock.ConvertToTicks(7f, TimeUnit.Hours);
                    lamp.GenieCanMakeWishAlarm = lamp.AddAlarm(SimClock.ConvertFromTicks(ticks, TimeUnit.Minutes), TimeUnit.Minutes,
                        lamp.SetGenieCanWishAgain, "Genie Wait Day To Grant Next Wish", AlarmType.AlwaysPersisted);
                }
            }
        }

        internal static bool Escape(Sim genie, Sim previous, WishCommit commit)
        {
            GenieLamp lamp = Lamp(genie);
            if (lamp == null || genie.IsSelectable || genie.Household == Household.ActiveHousehold || previous.Household == null) return false;
            Sims3.Gameplay.Inventory original = lamp.InInventory && lamp.ItemComp != null ? lamp.ItemComp.InventoryParent : null;
            bool ownedFloor = original == null && lamp.InWorld && previous.LotHome != null && lamp.LotCurrent == previous.LotHome;
            if (!ownedFloor && (original == null || original.Owner != previous)) return false;
            Vector3 position = lamp.Position;
            LampHandoff handoff = new LampHandoff();
            handoff.Lamp = lamp; handoff.PreviousHousehold = previous.Household.HouseholdId; handoff.ReturnQueuedAt = SimClock.CurrentTicks;
            if (sHandoffs == null) sHandoffs = new List<LampHandoff>();
            sHandoffs.Add(handoff);
            if (original != null && !original.TryToRemove(lamp)) { sHandoffs.Remove(handoff); return false; }
            bool queued = false;
            try
            {
                lamp.RemoveFromWorld();
                queued = lamp.PlayReturnToLamp();
            }
            finally
            {
                if (!queued)
                {
                    sHandoffs.Remove(handoff);
                    if (original != null) original.ForceAdd(lamp);
                    else if (ownedFloor)
                    {
                        lamp.SetPosition(position);
                        lamp.AddToWorld();
                    }
                }
            }
            if (!queued) return false;
            commit.EffectApplied();
            RemoveOldControl(genie);
            foreach (OpportunityNames step in FreedomSteps) previous.OpportunityManager.ClearOpportunity(OpportunityCategory.Special, step);
            return true;
        }

        internal static void Tick(Sim[] sims)
        {
            if (sHandoffs == null || sHandoffs.Count == 0) return;
            foreach (LampHandoff handoff in new List<LampHandoff>(sHandoffs))
            {
                GenieLamp lamp = handoff.Lamp;
                if (lamp == null || lamp.HasBeenDestroyed) { sHandoffs.Remove(handoff); continue; }
                if (lamp.mGenieDescription == null) continue;
                Sim summoned = lamp.mGenieDescription.CreatedSim;
                if (summoned != null)
                {
                    RemoveOldControl(summoned);
                    bool returning = summoned.CurrentInteraction is GenieLamp.ReturnToLamp ||
                        summoned.InteractionQueue != null && summoned.InteractionQueue.HasInteractionOfType(GenieLamp.ReturnToLamp.Singleton);
                    if (!returning && SimClock.CurrentTicks >= handoff.ReturnQueuedAt + SimClock.ConvertToTicks(5f, TimeUnit.Minutes))
                    {
                        handoff.ReturnQueuedAt = SimClock.CurrentTicks;
                        lamp.PlayReturnToLamp();
                    }
                    continue;
                }
                OccultGenie occult = lamp.mGenieDescription.OccultManager == null ? null :
                    lamp.mGenieDescription.OccultManager.GetOccultType(OccultTypes.Genie) as OccultGenie;
                if (occult == null) continue;
                Sim receiver = null;
                foreach (Sim next in sims)
                {
                    if (!CanReceiveLamp(next, handoff)) continue;
                    ulong id = next.SimDescription.SimDescriptionId;
                    if (id == handoff.ReceiverId) { receiver = next; break; }
                    if (receiver == null || id < receiver.SimDescription.SimDescriptionId) receiver = next;
                }
                if (receiver == null) continue;
                handoff.ReceiverId = receiver.SimDescription.SimDescriptionId;
                if (receiver.Inventory.TryToAdd(lamp))
                {
                    occult.Summoner = receiver;
                    sHandoffs.Remove(handoff);
                }
                else handoff.ReceiverId = 0;
            }
        }

        private static bool CanReceiveLamp(Sim next, LampHandoff handoff)
        {
            return next != null && !next.HasBeenDestroyed && next.SimDescription != null && next.SimDescription.IsHuman &&
                next.SimDescription.YoungAdultOrAbove && !next.SimDescription.IsDead && next.Household != null &&
                next.Household != Household.ActiveHousehold && next.Household.HouseholdId != handoff.PreviousHousehold &&
                next.LotHome != null && next.Inventory != null;
        }

        private static void RemoveOldControl(Sim genie)
        {
            genie.Interactions.RemoveAll(delegate(InteractionObjectPair pair) { return GenieWishMenu.IsLampWish(pair.InteractionDefinition); });
        }

        internal static void ResetSaved() { sHandoffs = null; }
    }
}
