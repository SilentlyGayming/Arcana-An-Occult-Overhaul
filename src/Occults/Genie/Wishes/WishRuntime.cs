namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Careers;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.EventSystem;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;

    [Persistable]
    internal sealed class WishRecord
    {
        internal bool CheatDeath;
        internal bool CheatDeathAttempted;
        internal int Escapes;
        internal long JoyEnds;
        internal long SadEnds;
        internal long LoveRevealAt;
        internal bool ConcealedJoy;
        internal ulong TemporaryLoveTarget;
        internal bool TemporaryLoveHadNativeFlag;
        internal long WorldEnds;
        internal int WorldKind;
        internal bool WorldOwnsTrait;
        internal long FateSealEnds;
        internal ulong FateVictim;
        internal ulong FateDeathIssuer;
        internal long FateDeathUntil;
        internal bool FateDeathVisible;
        internal bool YouthPending;
        internal ulong YouthViewer;
        internal bool CareerPending;
        internal OccupationNames CareerGuid;
        internal long CareerExpires;
        internal bool WorkStarted;
        internal bool WaitForCurrentShift;
        internal float PenaltyRemaining;
        internal float LastPerformance;
        internal int LastCareerLevel;
        internal long[] BlessingEnds = new long[BlessingRules.Count];
        internal int Desire;
        internal ulong DesireGenie;
        internal long DesireAsked;
        internal bool DesireOpen;
        internal float AthleticBonus;
        internal bool InLamp;
        internal bool AdviceLent;
        internal long BlessingCooldownEnds;
        internal void ScheduleLoveReveal(long when)
        {
            if (LoveRevealAt == 0 || when < LoveRevealAt) LoveRevealAt = when;
        }

        internal bool TakeLoveReveal(long now)
        {
            if (LoveRevealAt <= 0 || LoveRevealAt > now) return false;
            LoveRevealAt = 0;
            return true;
        }

        internal bool TakeJoyEnd(long now)
        {
            if (JoyEnds <= 0 || JoyEnds > now) return false;
            JoyEnds = 0;
            return true;
        }

        internal WishRecord Clone()
        {
            WishRecord copy = (WishRecord)MemberwiseClone();
            copy.BlessingEnds = (long[])Blessings().Clone();
            copy.AdviceLent = false;
            return copy;
        }

        internal long[] Blessings()
        {
            if (BlessingEnds == null || BlessingEnds.Length != BlessingRules.Count)
            {
                long[] ends = new long[BlessingRules.Count];
                if (BlessingEnds != null) Array.Copy(BlessingEnds, ends, Math.Min(BlessingEnds.Length, ends.Length));
                BlessingEnds = ends;
            }
            return BlessingEnds;
        }
    }

    internal static class WishState
    {
        [Persistable(false)] private static AlarmHandle alarm = AlarmHandle.kInvalidHandle;
        [Persistable(false)] private static EventListener work, death;

        internal static WishRecord Read(SimDescription sim, bool create)
        {
            if (sim == null || sim.SkillManager == null) return null;
            WishEffectSkill skill = sim.SkillManager.GetElement(WishEffectSkill.WishGuid) as WishEffectSkill;
            if (skill == null && create)
            {
                WishEffectRegistration.Register();
                sim.SkillManager.AddElement(WishEffectSkill.WishGuid);
                skill = sim.SkillManager.GetElement(WishEffectSkill.WishGuid) as WishEffectSkill;
            }
            return skill == null ? null : skill.Record;
        }

        internal static long After(float hours)
        { return SimClock.CurrentTicks + SimClock.ConvertToTicks(hours, TimeUnit.Hours); }

        internal static void Prepare()
        {
            Guard("Registering wish records", WishEffectRegistration.Register);
            Guard("Registering wish moodlets", WishBuffs.Register);
            Guard("Installing wish death protection", WishDeath.Install);
            Guard("Installing wish menus", GenieWishMenu.Prepare);
        }
        private static void Guard(string operation, Sims3.UI.Function action)
        {
            try { action(); }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce(operation, error); }
        }
        internal static void Start()
        {
            Stop(); Prepare(); GenieBlessings.Start(); Tick();
            alarm = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, Tick, 1f, TimeUnit.Minutes,
                "Arcana wish effects", AlarmType.NeverPersisted, null);
            try
            {
                work = EventTracker.AddListener(EventTypeId.kWentToWork, OnWork);
                death = EventTracker.AddListener(EventTypeId.kSimDied, WishFate.OnDeath);
            }
            catch { Stop(); throw; }
        }
        internal static void Stop()
        {
            MagicLifecycle.RemoveAlarm(ref alarm);
            GenieBlessings.Stop();
            MagicLifecycle.RemoveListener(ref work);
            MagicLifecycle.RemoveListener(ref death);
        }

        private static ListenerAction OnWork(Event e)
        {
            Sim sim = e.Actor as Sim;
            if (sim != null) Update(sim);
            return ListenerAction.Keep;
        }

        internal static void Tick()
        {
            WishAging.Tick();
            Sim[] sims = Sims3.Gameplay.Queries.GetObjects<Sim>();
            foreach (Sim sim in sims)
            {
                try { Update(sim); }
                catch (ResetException) { throw; }
                catch (Exception error) { JournalBootstrap.ReportOnce("Updating wish effects", error); }
            }
            Guard("Updating wish repossession", WishRepossession.Tick);
            Guard("Updating wish lamp handoffs", delegate { WishLamp.Tick(sims); });
            Guard("Updating the Blessing of Harmony", delegate { HarmonyBlessing.Sync(sims); });
        }

        private static void Update(Sim sim)
        {
            if (sim == null || sim.HasBeenDestroyed || sim.BuffManager == null) return;
            WishBuffs.SyncExhaustion(sim, GeniePower.Read(sim.SimDescription, false));
            WishBuffs.Refresh(sim);
            WishEffectSkill travel = sim.SkillManager == null ? null : sim.SkillManager.GetElement(WishEffectSkill.WishGuid) as WishEffectSkill;
            if (travel != null) travel.RestoreTravelBuffs(sim);
            WishRecord state = travel == null ? null : travel.Record;
            if (state == null) return;
            state.Blessings();
            GenieBlessings.Update(sim, state);
            LampRetreat.Check(sim, state);
            long now = SimClock.CurrentTicks;
            WishConsequences.UpdateWorld(sim, state, now);
            WishFate.Update(sim, state);
            WishAging.Poll(sim, state);
            if (state.LoveRevealAt > 0 && state.LoveRevealAt <= now && WishConsequences.EndLove(sim, state) && state.TakeLoveReveal(now))
            {
                GenieOutcomeBuffs.Give(sim, "LoveUnwished", 24f);
                WishFeedback.Show(sim, sim, "Arcana.Genie.Wish.Failure.LoveReveal", sim.SimDescription.FirstName);
            }
            EndJoy(sim, state, now);
            if (state.JoyEnds > now && state.ConcealedJoy) WishBuffs.ShowConcealedJoy(sim);
            if (!state.CareerPending) return;
            Occupation career = sim.SimDescription.CareerManager == null ? null : sim.SimDescription.CareerManager.Occupation;
            if (now >= state.CareerExpires || career == null || career.Guid != state.CareerGuid)
            { ClearCareer(sim, state); return; }
            if (state.WaitForCurrentShift)
            {
                if (!career.IsAtWork) state.WaitForCurrentShift = false;
                return;
            }
            if (career.IsAtWork)
            {
                float performance = WishRules.NormalizedPerformance(career.Performance, career is XpBasedCareer);
                if (!state.WorkStarted)
                {
                    state.WorkStarted = true;
                    state.LastPerformance = performance;
                    state.LastCareerLevel = career.Level;
                    state.PenaltyRemaining = WishRules.CareerPenalty;
                    WishBuffs.GiveWrong(sim, 24f, -10);
                }
                if (career.Level != state.LastCareerLevel) { ClearCareer(sim, state); return; }
                float gained = Math.Max(0f, performance - state.LastPerformance);
                float withheld = Math.Min(gained, state.PenaltyRemaining);
                if (withheld > 0f)
                {
                    XpBasedCareer xp = career as XpBasedCareer;
                    float units = xp != null && career.Performance > 0f ? xp.Experience / career.Performance / 100f : 1f;
                    career.UpdatePerformanceOrExperience(-withheld * units);
                    state.PenaltyRemaining -= withheld;
                }
                state.LastPerformance = WishRules.NormalizedPerformance(career.Performance, career is XpBasedCareer);
            }
            else if (state.WorkStarted) ClearCareer(sim, state);
        }

        internal static void JoyExpired(Sim sim)
        {
            WishRecord state = sim == null ? null : Read(sim.SimDescription, false);
            if (state != null && state.JoyEnds > 0) EndJoy(sim, state, SimClock.CurrentTicks);
        }

        private static void EndJoy(Sim sim, WishRecord state, long now)
        {
            if (!state.TakeJoyEnd(now)) return;
            bool concealed = state.ConcealedJoy;
            state.ConcealedJoy = false;
            sim.BuffManager.RemoveElement(WishBuffs.ConcealedHappiness);
            sim.BuffManager.RemoveElement(WishBuffs.BorrowedJoy);
            if (state.SadEnds > now)
            {
                GenieOutcomeBuffs.Give(sim, "JoyGone", SimClock.ConvertFromTicks(state.SadEnds - now, TimeUnit.Hours));
                if (concealed) WishFeedback.Show(sim, sim, "Arcana.Genie.Wish.Failure.HappinessReveal", sim.SimDescription.FirstName);
            }
        }

        private static void ClearCareer(Sim sim, WishRecord state)
        {
            state.CareerPending = false; state.CareerGuid = (OccupationNames)0; state.WorkStarted = false; state.PenaltyRemaining = 0;
            sim.BuffManager.RemoveElement(WishBuffs.CareerSetback);
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;
    using global::Sims3.UI;

    // Holds a Genie and wisher only while a wish runs, so a queued or loaded wish must reserve again.
    internal sealed class WishReservation : IDisposable
    {
        [Persistable(false)] private static readonly Dictionary<ulong, bool> Participants = new Dictionary<ulong, bool>();
        private readonly ulong genie;
        private readonly ulong wisher;
        private bool released;

        private WishReservation(ulong genie, ulong wisher)
        {
            this.genie = genie;
            this.wisher = wisher;
        }

        internal static WishReservation TryAcquire(ulong genie, ulong wisher)
        {
            if (genie == 0 || wisher == 0 || Participants.ContainsKey(genie) || Participants.ContainsKey(wisher)) return null;
            Participants.Add(genie, true);
            if (wisher != genie) Participants.Add(wisher, true);
            return new WishReservation(genie, wisher);
        }

        public void Dispose()
        {
            if (released) return;
            released = true;
            Participants.Remove(genie);
            Participants.Remove(wisher);
        }
    }

    internal delegate void WishCommitSignal();

    internal sealed class WishCommit
    {
        private readonly WishCommitSignal pay;
        internal bool Applied { get; private set; }

        internal WishCommit(WishCommitSignal pay)
        { this.pay = pay; }

        // Marks the outcome as applied before paying, so a failing payment notice can never repeat the effect.
        internal void EffectApplied()
        {
            if (Applied) return;
            Applied = true;
            pay();
        }
    }

    internal static class WishRendezvous
    {
        internal static bool Approach(Sim wisher, Sim genie)
        {
            if (wisher == null || genie == null || wisher.HasBeenDestroyed || genie.HasBeenDestroyed) return false;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (wisher.HasExitReason(ExitReason.Default) || genie.HasBeenDestroyed || genie.LotCurrent == null) return false;
                Route route = wisher.CreateRoute();
                route.PlanToPointRadialRange(genie.Position, 1f, 3.5f, RouteDistancePreference.PreferNearestToRouteDestination,
                    RouteOrientationPreference.TowardsObject, genie.LotCurrent.LotId, new int[] { genie.RoomId });
                route.DoRouteFail = false;
                if (wisher.DoRoute(route)) return true;
                wisher.RemoveExitReason(ExitReason.RouteFailed);
            }
            return false;
        }
    }

    [Persistable]
    public sealed class WishParticipant : Interaction<Sim, Sim>
    {
        public static readonly InteractionDefinition Singleton = new Definition();
        internal bool ApproachGenie;
        protected override bool Run()
        {
            bool synced = false;
            try
            {
                if (!StartSync(false, false, null, 0f, false)) return false;
                synced = true;
                if (ApproachGenie && !WishRendezvous.Approach(Actor, Target)) return false;
                Actor.LoopIdle();
                Actor.SynchronizationLevel = Sim.SyncLevel.Committed;
                if (!Actor.WaitForSynchronizationLevelWithSim(Target, Sim.SyncLevel.Committed, 60f)) return false;
                FinishLinkedInteraction(false);
                WaitForSyncComplete(10f);
                return true;
            }
            finally
            {
                if (synced) Actor.ClearSynchronizationData();
            }
        }
        public override void Cleanup()
        {
            if (Actor != null && Actor.SynchronizationTarget == Target) Actor.ClearSynchronizationData();
            base.Cleanup();
        }
        [DoesntRequireTuning]
        private sealed class Definition : InteractionDefinition<Sim, Sim, WishParticipant>
        {
            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip) { return true; }
            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair)
            { return Localization.LocalizeString(actor.IsFemale, "Gameplay/Actors/Sim/GoMakeWish:InteractionName"); }
        }
    }

    internal static class WishFeedback
    {
        internal static string SuccessKey(WishKind kind, bool evil)
        {
            switch (kind)
            {
                case WishKind.WorldPeace: return evil ? "Arcana.Genie.Wish.Success.Misery" : "Arcana.Genie.Wish.Success.Peace";
                case WishKind.Resurrect: return "Arcana.Genie.Wish.Success.Resurrect";
                case WishKind.MoreWishes: return "Arcana.Genie.Wish.Success.More";
                case WishKind.Love: return "Arcana.Genie.Wish.Success.Love";
                case WishKind.LongLife: return "Arcana.Genie.Wish.Success.LongLife";
                case WishKind.LargeFamily: return "Arcana.Genie.Wish.Success.Family";
                case WishKind.Happiness: return "Arcana.Genie.Wish.Success.Happiness";
                case WishKind.Fortune: return "Arcana.Genie.Wish.Success.Fortune";
                case WishKind.Beauty: return "Arcana.Genie.Wish.Success.Beauty";
                case WishKind.FreeGenie: return "Arcana.Genie.Wish.Success.Freedom";
                case WishKind.CheatDeath: return "Arcana.Genie.Wish.Success.CheatDeath";
                case WishKind.Youth: return "Arcana.Genie.Wish.Success.Youth";
                case WishKind.Fame: return "Arcana.Genie.Wish.Success.Fame";
                default: return null;
            }
        }

        internal static void Show(Sim viewer, Sim subject, string key, params object[] args)
        {
            if (key == null || viewer == null || viewer.HasBeenDestroyed) return;
            ObjectGuid portrait = subject == null || subject.HasBeenDestroyed ? viewer.ObjectId : subject.ObjectId;
            viewer.ShowTNSIfSelectable(JournalText.Format(key, args), StyledNotification.NotificationStyle.kGameMessagePositive, portrait);
        }

        internal static void Result(Sim viewer, Sim wisher, WishKind kind, bool succeeded, bool scandal,
            string person, int amount)
        {
            if (succeeded && kind == WishKind.Youth) return;
            bool evil = wisher.HasTrait(Sims3.Gameplay.ActorSystems.TraitNames.Evil);
            string failure = succeeded ? null : kind == WishKind.WorldPeace && evil
                ? "Arcana.Genie.Wish.Failure.WorldMisery" : WishRules.FailureKey(kind, scandal);
            object detail = kind == WishKind.MoreWishes || kind == WishKind.Fortune ? (object)amount : person;
            Show(viewer, wisher, failure ?? SuccessKey(kind, evil), wisher.SimDescription.FirstName, detail);
        }
    }
}
