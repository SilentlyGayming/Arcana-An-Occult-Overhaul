namespace Arcana
{
    using global::System;
    using global::System.Collections.Generic;
    using global::System.Reflection;
    using global::Sims3.Gameplay;
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.Gameplay.ActiveCareer.ActiveCareers;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.Careers;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Objects;
    using global::Sims3.Gameplay.Situations;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;
    using global::Sims3.SimIFace.CAS;

    [Persistable]
    public sealed class ClownSobbing : Interaction<Sim, Sim>, Sims3.Gameplay.Interfaces.IAllowFacialIdles
    {
        internal bool Wander;
        internal bool CryStarted, CryFinished;
        internal bool WalkRequested = false;
        internal SupernaturalVisit Visit;
        internal bool Arrival, Cry, Leaving, WalkBack;
        private bool smokeStarted;
        private bool eventFired;
        private int version;
        private static readonly string[] reactions =
        {
            "cry",
            "weep",
            "cryShort",
            "sigh"
        };
        private bool Owned
        {
            get
            {
                return version == SupernaturalVisitors.WorldVersion && SupernaturalVisitors.OwnsClown(Visit, Actor, Leaving) && (Leaving ? Visit.Departure : Visit.Action) == this;
            }
        }

        protected override bool Run()
        {
            version = SupernaturalVisitors.WorldVersion;
            if (!Owned || Actor.IsSleeping)
                return false;
            StandardEntry(false);
            try
            {
                if (!Owned || Actor.HasExitReason(ExitReason.Default))
                    return false;
                SupernaturalVisitors.SadFace(Actor);
                if (Leaving)
                {
                    if (WalkBack)
                    {
                        GameObject source = SupernaturalVisitors.ClownSource(Visit);
                        if (source != null && source.LotCurrent == Actor.LotCurrent && Actor.RoutingComponent != null)
                        {
                            Vector3 point = World.SnapToFloor(source.Position);
                            if (Actor.RoomId != source.RoomId || (Actor.Position - point).LengthSqr() > 6.25f)
                            {
                                Route route = Actor.RoutingComponent.CreateRoute();
                                route.DoRouteFail = false;
                                if (route.PlanToPointRadialRange(point, 0.6f, 2.5f, RouteDistancePreference.PreferNearestToRouteOrigin, RouteOrientationPreference.TowardsObject, Visit.LotId, new int[] { source.RoomId }).Succeeded() && Owned)
                                    Actor.RoutingComponent.DoRoute(route);
                            }
                        }
                    }

                    // A cancelled interaction is retried in place on the next upkeep.
                    if (!Owned || Actor.HasExitReason(ExitReason.Default))
                        return false;
                    Visit.ExitBy = SimClock.CurrentTicks + SimClock.ConvertToTicks(SupernaturalVisitorRules.ExitLimit, TimeUnit.Minutes);
                    Play("spellFadeOut");
                    return eventFired;
                }

                if (Arrival && Visit.Arriving)
                {
                    Play("spellFadeIn");
                    if (!Owned || Visit.Arriving || Actor.HasExitReason(ExitReason.Default))
                        return false;
                    // Start walking in this interaction, without waiting for the next upkeep.
                    Arrival = Wander = false;
                    bool moved = FirstWalk();
                    if (!Owned)
                        return false;
                    if (Actor.HasExitReason(ExitReason.Default))
                        return false;
                    Visit.NextMove = SimClock.CurrentTicks + SimClock.ConvertToTicks(moved ? 5f : 0f, TimeUnit.Minutes);
                    // No usable path in a crowded room. React now instead of idling.
                    Cry = !moved;
                }

                if (!Owned || Actor.HasExitReason(ExitReason.Default))
                    return false;
                if (Cry)
                {
                    CryStarted = true;
                    string clip = reactions[Visit.NextClip];
                    Visit.NextClip = (Visit.NextClip + 1) % reactions.Length;
                    float delay = RandomUtil.GetFloat(SupernaturalVisitorRules.ClownCryMinMinutes, SupernaturalVisitorRules.ClownCryMaxMinutes);
                    Visit.NextAction = SimClock.CurrentTicks + SimClock.ConvertToTicks(delay, TimeUnit.Minutes);
                    Play(clip);
                    CryFinished = eventFired;
                }

                if (Wander && Owned && !Actor.HasExitReason(ExitReason.Default))
                {
                    Visit.NextMove = SimClock.CurrentTicks + SimClock.ConvertToTicks(10f, TimeUnit.Minutes);
                    Move();
                }

                return true;
            }
            finally
            {
                StandardExit(false, false);
            }
        }

        private bool FirstWalk()
        {
            if (Actor.RoutingComponent == null)
                return false;
            Vector3 origin = Actor.Position;
            Route route = Actor.RoutingComponent.CreateRoute();
            route.DoRouteFail = false;
            if (!route.PlanToPointRadialRange(origin, 1.5f, 4f, RouteDistancePreference.PreferFurthestFromRouteOrigin, RouteOrientationPreference.AwayFromObject, Visit.LotId, new int[] { Actor.RoomId }).Succeeded() || !Owned || Actor.HasExitReason(ExitReason.Default))
                return false;
            return Actor.RoutingComponent.DoRoute(route) && Owned && (Actor.Position - origin).LengthSqr() > 0.25f;
        }

        private void Move()
        {
            Lot lot = Actor.LotCurrent;
            GameObject source = SupernaturalVisitors.ClownSource(Visit);
            if (source == null || lot == null)
                return;
            if (!Arrival && RandomUtil.RandomChance(25f))
            {
                Vector3 home = World.SnapToFloor(source.Position);
                if ((Actor.Position - home).LengthSqr() > 16f)
                {
                    Actor.RouteToPointRadialRange(home, 1f, 2.5f);
                    return;
                }
            }

            if (RandomUtil.RandomChance(35f))
            {
                Sim target = null;
                float nearestSquared = 225f;
                foreach (Sim sim in lot.GetSims())
                {
                    if (sim == null || sim == Actor || sim.HasBeenDestroyed || !sim.InWorld || sim.IsSleeping || sim.SimDescription == null || !sim.SimDescription.IsHuman || sim.SimDescription.IsGhost)
                        continue;
                    float distanceSquared = Actor.GetDistanceToObjectSquared(sim);
                    if (distanceSquared > 16f && distanceSquared < nearestSquared)
                    {
                        target = sim;
                        nearestSquared = distanceSquared;
                    }
                }

                if (target != null)
                {
                    Actor.RouteToPointRadialRange(target.Position, 2f, 3f);
                    return;
                }
            }

            Vector3 point = lot.GetRandomPosition(true, false);
            if (point == Vector3.Invalid || (point - Actor.Position).LengthSqr() < 9f)
            {
                point = Actor.Position;
                point.x += RandomUtil.CoinFlip() ? 4f : -4f;
                point.z += RandomUtil.CoinFlip() ? 3f : -3f;
            }

            World.FindGoodLocationParams search = new World.FindGoodLocationParams(point);
            search.MaximumSearchRadius = 4f;
            Vector3 floor, forward;
            if (World.FindGoodLocation(Actor.ObjectId, search, out floor, out forward) && LotManager.GetLotAtPoint(floor) == lot && (Actor.Position - floor).LengthSqr() > 4f && (Actor.RoomId == 0 || World.GetRoomId(floor) != 0))
                Actor.RouteToPoint(floor);
            else
            {
                search = new World.FindGoodLocationParams(Actor.Position);
                search.MaximumSearchRadius = 6f;
                search.RequiredRoomID = Actor.RoomId;
                search.BooleanConstraints |= FindGoodLocationBooleans.StayInRoom;
                search.StartPosition = Actor.Position + Actor.ForwardVector * 3f;
                if (World.FindGoodLocation(Actor.ObjectId, search, out floor, out forward) && LotManager.GetLotAtPoint(floor) == lot && (Actor.Position - floor).LengthSqr() > 1f)
                    Actor.RouteToPoint(floor);
            }
        }

        internal static bool Smoke(Sim sim)
        {
            // World-space one-shot. It must survive an invisible or fading actor.
            try
            {
                if (GameUtils.IsInstalled(ProductVersion.EP6) && StartSmoke("ep6GenieAppearSmoke_main", sim.Position))
                    return true;
                return StartSmoke("ep7WandDuelSmokeHit_main", sim.Position + Vector3.UnitY);
            }
            catch (ResetException)
            {
                throw;
            }
            catch (Exception error)
            {
                JournalBootstrap.ReportOnce("Tragic Clown smoke", error);
                return false;
            }
        }

        private static bool StartSmoke(string effect, Vector3 position)
        {
            VisualEffect fx = VisualEffect.Create(effect);
            if (fx == null)
                return false;
            try
            {
                fx.SetPosAndOrient(position, Vector3.UnitX, Vector3.UnitZ);
                if (!fx.Start(VisualEffect.TransitionType.HardTransition))
                    return false;
                fx.SetAutoDestroy(true);
                fx = null;
                return true;
            }
            finally
            {
                if (fx != null)
                    fx.Dispose();
            }
        }

        private void FinishFade()
        {
            if (Leaving && !Visit.Faded)
            {
                smokeStarted = Smoke(Actor);
                Actor.FadeOut(false, false, 0.45f);
                Visit.Faded = true;
            }
            else if (Arrival && Visit.Arriving)
            {
                if (!smokeStarted)
                    smokeStarted = Smoke(Actor);
                SupernaturalVisitors.Reveal(Visit, Actor);
            }
        }

        private void OnMotion(StateMachineClient sender, IEvent evt)
        {
            if (!Owned)
                return;
            eventFired = true;
            if (Arrival || Leaving)
                FinishFade();
            else
                SupernaturalVisitors.SadFace(Actor);
        }

        private void Play(string motion)
        {
            string name = "a_arcana_tragicClown_" + motion + "_x";
            eventFired = smokeStarted = false;
            bool transition = Arrival || Leaving;
            bool forced = false;
            try
            {
                if (Animation.ClipExists(name, ProductVersion.EP7))
                {
                    if (transition)
                    {
                        Animation.ForceAnimation(Actor.ObjectId, true);
                        forced = true;
                    }

                    // Match PlaySoloAnimation, retaining the client for the timed CLIP event.
                    StateMachineClient graph = StateMachineClient.Acquire(Actor, "solo_generic");
                    if (graph != null)
                    {
                        try
                        {
                            if (!Owned)
                                return;
                            graph.SetParameter("AnimationName", name, ProductVersion.EP7);
                            graph.SetActor("x", Actor);
                            graph.AddOneShotScriptEventHandler(101u, OnMotion);
                            graph.EnterState("x", "Enter");
                            if (Owned && Arrival)
                                smokeStarted = Smoke(Actor);
                            if (Owned)
                                graph.RequestState("x", "Play Animation");
                            if (Owned)
                                graph.RequestState("x", "Exit");
                        }
                        finally
                        {
                            graph.Dispose();
                        }
                    }
                }
                else if (Cry && Owned)
                    Actor.PlaySoloAnimation("a_trait_crybaby_x", true, ProductVersion.BaseGame);
            }
            finally
            {
                if (version == SupernaturalVisitors.WorldVersion)
                {
                    if (forced && Actor != null && !Actor.HasBeenDestroyed)
                        Animation.ForceAnimation(Actor.ObjectId, false);
                }
            }
        }

        public override void Cleanup()
        {
            if (Visit != null && Visit.Action == this)
                Visit.Action = null;
            if (Visit != null && Visit.Departure == this)
                Visit.Departure = null;
            base.Cleanup();
        }

        [Persistable, DoesntRequireTuning]
        public sealed class Definition : InteractionDefinition<Sim, Sim, ClownSobbing>
        {
            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair)
            {
                return JournalText.Get("Arcana.Visitors.Clown.Sob");
            }

            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                return !autonomous && actor == target && SupernaturalVisitors.CanDirectClown(actor);
            }
        }
    }

    internal static class GhostGraves
    {
        // Never choose between two graves claiming the same Sim.
        internal static IEnumerable<Urnstone> Available()
        {
            Dictionary<ulong, Urnstone> graves = new Dictionary<ulong, Urnstone>();
            foreach (Urnstone grave in Sims3.Gameplay.Queries.GetObjects<Urnstone>())
            {
                if (grave == null || grave.HasBeenDestroyed || grave.DeadSimsDescription == null) continue;
                ulong id = grave.DeadSimsDescription.SimDescriptionId;
                if (id != 0) graves[id] = graves.ContainsKey(id) ? null : grave;
            }
            foreach (Urnstone grave in graves.Values)
                if (Ready(grave)) yield return grave;
        }

        internal static bool Ready(Urnstone grave)
        {
            if (grave == null || grave.HasBeenDestroyed || grave.InUse || (!grave.InWorld && !grave.InInventory) || grave.LotCurrent == null) return false;
            SimDescription dead = grave.DeadSimsDescription;
            if (dead == null || !dead.IsValidDescription || !dead.IsGhost || !dead.IsDead ||
                dead.HasActiveRole) return false;
            Sim ghost = dead.CreatedSim;
            if (!dead.IsPlayableGhost && dead.Household != null && dead.Household != Household.NpcHousehold) return false;
            if (ghost == null) return true;
            return !ghost.HasBeenDestroyed && ghost.InWorld && ghost.SimDescription == dead &&
                ghost.InteractionQueue != null && ghost.DeathReactionBroadcast == null && !ghost.IsDying() &&
                !(ghost.CurrentInteraction is Urnstone.KillSim) &&
                !ghost.InteractionQueue.HasInteractionOfType(Urnstone.ReturnToGrave.Singleton) &&
                (ghost.CurrentInteraction == null || !(ghost.CurrentInteraction.InteractionDefinition is
                    Sims3.Gameplay.Socializing.SocialInteractionB.DefinitionDeathInteraction));
        }
    }

    internal static class SupernaturalVisitors
    {
        internal const string Spirits = "household_restless_spirits";
        [PersistableStatic] private static List<SpiritVisit> sSpirits;

        [Persistable]
        private sealed class SpiritVisit
        {
            internal Urnstone Grave;
            internal ulong SimId, ObjectId, LotId;
            internal long End, NextFear;
        }

        internal const string Clown = "household_tears_of_a_clown";
        [PersistableStatic]
        private static List<SupernaturalVisit> sVisits;
        [PersistableStatic]
        private static List<SupernaturalVisitCooldown> sCooldowns;
        [PersistableStatic]
        private static List<SupernaturalReserve> sReserves;
        [Persistable(false)]
        private static bool busy;
        [Persistable(false)]
        private static int worldVersion;
        private static readonly PropertyInfo JobLot = typeof(Job).GetProperty("Lot", BindingFlags.Instance | BindingFlags.NonPublic);
        private static List<SupernaturalVisit> Visits
        {
            get
            {
                if (sVisits == null)
                    sVisits = WorldStateOwnership.Own("supernaturalVisits", new List<SupernaturalVisit>());
                return sVisits;
            }
        }

        private static List<SupernaturalVisitCooldown> Cooldowns
        {
            get
            {
                if (sCooldowns == null)
                    sCooldowns = WorldStateOwnership.Own("supernaturalVisitorCooldowns", new List<SupernaturalVisitCooldown>());
                return sCooldowns;
            }
        }

        private static List<SupernaturalReserve> Reserves
        {
            get
            {
                if (sReserves == null)
                    sReserves = WorldStateOwnership.Own("supernaturalVisitorReserves", new List<SupernaturalReserve>());
                return sReserves;
            }
        }

        internal static int WorldVersion
        {
            get
            {
                return worldVersion;
            }
        }

        internal static bool HasVisits
        {
            get
            {
                return sVisits != null && sVisits.Count != 0;
            }
        }

        private static long Hours(float hours)
        {
            return SimClock.ConvertToTicks(hours, TimeUnit.Hours);
        }

        private static long Minutes(float minutes)
        {
            return SimClock.ConvertToTicks(minutes, TimeUnit.Minutes);
        }

        internal static void Suspend()
        {
            worldVersion++;
            busy = false;
        }

        internal static void ReconcileWorld(bool transitioning)
        {
            WorldStateOwnership.Reconcile("spiritVisits", ref sSpirits, transitioning);
            WorldStateOwnership.Reconcile("supernaturalVisits", ref sVisits, transitioning);
            WorldStateOwnership.Reconcile("supernaturalVisitorCooldowns", ref sCooldowns, transitioning);
            WorldStateOwnership.Reconcile("supernaturalVisitorReserves", ref sReserves, transitioning);
            if (sReserves != null)
                sReserves.RemoveAll(delegate (SupernaturalReserve r)
                {
                    return r == null || !r.LivingClown;
                });
            if (sCooldowns != null)
                sCooldowns.RemoveAll(delegate (SupernaturalVisitCooldown c)
                {
                    return c == null || (!c.Clown && !c.SpiritWave);
                });
            if (sVisits != null)
                for (int i = sVisits.Count - 1; i >= 0; i--)
                {
                    SupernaturalVisit old = sVisits[i];
                    if (old != null && old.LivingClown)
                        continue;
                    sVisits.RemoveAt(i);
                    if (old == null)
                        continue;
                    Sim visitor = FindVisitor(old);
                    if (visitor != null && !visitor.IsSelectable)
                        ReleaseVisitor(old, visitor);
                }

            Suspend();
        }

        internal static void ClearSaved()
        {
            sVisits = null;
            sSpirits = null;
            sCooldowns = null;
            sReserves = null;
            Suspend();
        }

        private static int CountVisitors()
        {
            int count = 0;
            foreach (SupernaturalVisit visit in Visits)
                if (visit != null && visit.LivingClown)
                    count++;
            return count;
        }

        private static SupernaturalVisitCooldown StartVisitCooldown(ulong lotId, long now, bool clown)
        {
            float interval = clown ? SupernaturalVisitorRules.ClownInterval : 3f;
            foreach (SupernaturalVisitCooldown cooldown in Cooldowns)
            {
                if (cooldown == null || cooldown.Clown != clown || cooldown.LotId != lotId)
                    continue;
                if (cooldown.Next > now)
                    return null;
                cooldown.Next = now + Hours(interval);
                return cooldown;
            }

            // The first visit waits a full interval.
            Cooldowns.Add(new SupernaturalVisitCooldown { LotId = lotId, Clown = clown, SpiritWave = !clown, Next = now + Hours(interval) });
            return null;
        }

        private static bool SpawnVisitor(GameObject source, long now)
        {
            ulong sourceId = ActiveSourceId(source);
            if (sourceId == 0UL)
                return false;
            Lot lot = source.LotCurrent;
            if (CountVisitors() >= SupernaturalVisitorRules.MaxClowns)
                return false;
            if (HasGhostHunterJob(lot))
                return false;
            return SpawnClown(source, sourceId, now);
        }

        private static ulong ActiveSourceId(GameObject source)
        {
            if (source == null || source.HasBeenDestroyed || !EnchantmentRuntime.IsPlaced(source) || source.LotCurrent.IsWorldLot || EnchantmentRuntime.BaneOn(source.LotCurrent))
                return 0UL;
            List<EnchantmentRecord> records = EnchantmentRuntime.PlacedOn(source.LotCurrent);
            if (records != null)
                foreach (EnchantmentRecord record in records)
                    if (record.Recipe == Clown && EnchantmentRuntime.IsLive(record) && EnchantmentRuntime.Resolve(record) == source)
                        return record.Id;
            return 0UL;
        }

        internal static GameObject ClownSource(SupernaturalVisit visit)
        {
            Lot lot = LotManager.GetLot(visit.LotId);
            if (lot == null || EnchantmentRuntime.BaneOn(lot))
                return null;
            List<EnchantmentRecord> records = EnchantmentRuntime.PlacedOn(lot);
            if (records != null)
                foreach (EnchantmentRecord record in records)
                {
                    if (record.Recipe != Clown || (visit.SourceId != 0UL && visit.SourceId != record.Id) || !EnchantmentRuntime.IsLive(record))
                        continue;
                    GameObject source = EnchantmentRuntime.Resolve(record);
                    if (!EnchantmentRuntime.IsPlaced(source) || source.LotCurrent != lot)
                        continue;
                    // Visits saved before source tracking bind only once.
                    visit.SourceId = record.Id;
                    return source;
                }

            return null;
        }

        private static void CollectSources(Dictionary<ulong, GameObject> clowns, Dictionary<ulong, GameObject> spirits)
        {
            foreach (List<EnchantmentRecord> records in EnchantmentRuntime.VisitorLots.Values)
                foreach (EnchantmentRecord record in records)
                {
                    if (record == null)
                        continue;
                    if ((record.Recipe != Clown && record.Recipe != Spirits) || !EnchantmentRuntime.IsLive(record))
                        continue;
                    GameObject source = EnchantmentRuntime.Resolve(record);
                    if (!EnchantmentRuntime.IsPlaced(source) || source.LotCurrent.IsWorldLot || EnchantmentRuntime.BaneOn(source.LotCurrent))
                        continue;
                    Dictionary<ulong, GameObject> map = record.Recipe == Clown ? clowns : spirits;
                    if (!map.ContainsKey(source.LotCurrent.LotId))
                        map.Add(source.LotCurrent.LotId, source);
                }
        }

        private static void UpdateSpirits(Dictionary<ulong, GameObject> sources, long now, bool schedule, int version)
        {
            if (sSpirits == null) sSpirits = WorldStateOwnership.Own("spiritVisits", new List<SpiritVisit>());
            float hour = SimClock.Hours24;
            bool night = SupernaturalVisitorRules.IsNight(hour);
            for (int i = sSpirits.Count - 1; i >= 0; i--)
            {
                SpiritVisit visit = sSpirits[i];
                Urnstone grave = visit == null ? null : visit.Grave;
                Sim ghost = grave == null || grave.HasBeenDestroyed ? null : grave.MyGhost;
                if (ghost == null || ghost.HasBeenDestroyed || ghost.ObjectId.Value != visit.ObjectId ||
                    ghost.SimDescription == null || ghost.SimDescription.SimDescriptionId != visit.SimId ||
                    !ghost.SimDescription.IsGhost || ghost.IsSelectable || ghost.Household != Household.NpcHousehold ||
                    ghost.SimDescription.HasActiveRole || now >= visit.End || !night)
                {
                    sSpirits.RemoveAt(i);
                    continue;
                }
                if (now < visit.NextFear || !sources.ContainsKey(visit.LotId) || ghost.LotCurrent == null ||
                    ghost.LotCurrent.LotId != visit.LotId || !GhostGraves.Ready(grave) || HasGhostHunterJob(ghost.LotCurrent)) continue;
                visit.NextFear = now + Minutes(30f);
                HauntLot(ghost);
            }
            if (!night)
            {
                foreach (SupernaturalVisitCooldown timer in Cooldowns)
                    if (timer.SpiritWave) timer.Remaining = 0;
                return;
            }
            if (schedule)
                foreach (ulong lot in sources.Keys)
                {
                    SupernaturalVisitCooldown timer = StartVisitCooldown(lot, now, false);
                    if (timer == null || !RandomUtil.RandomChance(30f)) continue;
                    timer.Remaining = RandomUtil.GetInt(2, 3);
                    timer.NextArrival = now;
                }
            if (sSpirits.Count >= 6) return;
            foreach (SupernaturalVisitCooldown timer in Cooldowns)
            {
                GameObject source;
                if (!timer.SpiritWave || timer.Remaining <= 0 || timer.NextArrival > now ||
                    !sources.TryGetValue(timer.LotId, out source)) continue;
                int count = 0;
                foreach (SpiritVisit visit in sSpirits) if (visit.LotId == timer.LotId) count++;
                if (count >= 3 || HasGhostHunterJob(source.LotCurrent))
                {
                    timer.Remaining = 0;
                    continue;
                }
                timer.Remaining--;
                timer.NextArrival = now + Minutes(RandomUtil.GetFloat(10f, 20f));
                if (!InviteSpirit(source, now, hour, version)) timer.Remaining = 0;
                break;
            }
        }

        private static bool InviteSpirit(GameObject source, long now, float hour, int version)
        {
            Urnstone chosen = null;
            int count = 0;
            foreach (Urnstone grave in GhostGraves.Available())
            {
                SimDescription dead = grave.DeadSimsDescription;
                if (IsClown(dead) || dead.CreatedSim != null || !dead.IsHuman || !dead.TeenOrAbove || grave.InInventory ||
                    !grave.InWorld || grave.LotCurrent.IsWorldLot || EnchantmentRuntime.BaneOn(grave.LotCurrent)) continue;
                if (++count == 1 || RandomUtil.GetInt(1, count) == 1) chosen = grave;
            }
            if (chosen == null || version != worldVersion || chosen.GhostsInWorld(true) >= 15 ||
                !EnchantmentRuntime.IsPlaced(source) || EnchantmentRuntime.BaneOn(source.LotCurrent)) return false;
            Lot lot = source.LotCurrent;
            float duration = SupernaturalVisitorRules.SpiritDuration(hour, RandomUtil.GetFloat(2f, 4f));
            SimDescription owner = chosen.DeadSimsDescription;
            // The five-argument overload keeps the destination lot and schedules EA's return alarm.
            if (duration <= 0f || !chosen.GhostSpawn(false, source.Position, lot, false, duration) ||
                version != worldVersion || chosen.HasBeenDestroyed || chosen.DeadSimsDescription != owner) return false;
            Sim ghost = chosen.MyGhost;
            if (ghost == null || ghost.HasBeenDestroyed || ghost.LotCurrent != lot || ghost.IsSelectable || !owner.IsGhost ||
                !EnchantmentRuntime.IsPlaced(source) || source.LotCurrent != lot || EnchantmentRuntime.BaneOn(lot) ||
                ghost.Household != Household.NpcHousehold || ghost.SimDescription != owner) return false;
            sSpirits.Add(new SpiritVisit { Grave = chosen, SimId = owner.SimDescriptionId, ObjectId = ghost.ObjectId.Value,
                LotId = lot.LotId, End = now + Hours(duration), NextFear = now + Minutes(30f) });
            HauntLot(ghost);
            return true;
        }

        private static bool IsClown(SimDescription dead)
        {
            if (!dead.IsHuman || !dead.IsMale) return false;
            if (!string.IsNullOrEmpty(dead.FirstNameUnlocalized) && !string.IsNullOrEmpty(dead.LastNameUnlocalized) &&
                ResourceUtils.HashString64(dead.FirstNameUnlocalized) == 0xB1F8568BB746DCEFUL &&
                ResourceUtils.HashString64(dead.LastNameUnlocalized) == 0x3203C0BF9F8DBB48UL) return true;
            return dead.FirstName == JournalText.Get("Arcana.Visitors.Clown.FirstName") &&
                dead.LastName == JournalText.Get("Arcana.Visitors.Clown.LastName");
        }

        private static readonly Type Haunt = typeof(Sim).GetNestedType("Haunt", BindingFlags.NonPublic);

        private static void HauntLot(Sim ghost)
        {
            ScareNearbySims(ghost);
            if (Haunt == null || ghost.SoloInteractions == null || ghost.IsRouting ||
                ghost.InteractionQueue == null || ghost.InteractionQueue.Count != 0) return;
            foreach (InteractionObjectPair pair in ghost.SoloInteractions)
            {
                if (pair == null || pair.InteractionDefinition == null ||
                    pair.InteractionDefinition.GetType().DeclaringType != Haunt) continue;
                InteractionInstanceParameters args = new InteractionInstanceParameters(pair, ghost,
                    new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                GreyedOutTooltipCallback tooltip = null;
                if (pair.InteractionDefinition.Test(ref args, ref tooltip) != InteractionTestResult.Pass) return;
                InteractionInstance action = pair.InteractionDefinition.CreateInstanceFromParameters(ref args);
                if (action != null) ghost.InteractionQueue.AddNextIfPossibleAfterCheckingForDuplicates(action);
                return;
            }
        }

        private static void ScareNearbySims(Sim ghost)
        {
            foreach (Sim target in ghost.LotCurrent.GetSims())
            {
                if (target == null || target.HasBeenDestroyed || target.SimDescription == null ||
                    !target.SimDescription.IsHuman || target.SimDescription.ToddlerOrBelow || target.SimDescription.IsGhost ||
                    target.IsBrave || target.BuffManager == null || target.BuffManager.HasElement(BuffNames.Scared) ||
                    target.RoomId != ghost.RoomId || ghost.GetDistanceToObjectSquared(target) > 100f) continue;
                target.BuffManager.AddElement(BuffNames.Scared, 30f, Origin.FromGhostHaunting);
            }
        }

        internal static bool CanDirectClown(Sim sim)
        {
            if (sim == null || !HasVisits)
                return false;
            foreach (SupernaturalVisit visit in Visits)
                if (visit != null && visit.LivingClown && visit.Visitor == sim && CanManage(visit, sim))
                    return true;
            return false;
        }

        internal static Sim ActiveClown()
        {
            if (!HasVisits)
                return null;
            foreach (SupernaturalVisit visit in Visits)
            {
                if (visit == null || !visit.LivingClown || visit.Returning || visit.End <= SimClock.CurrentTicks)
                    continue;
                Sim sim = FindVisitor(visit);
                if (CanManage(visit, sim) && sim.LotCurrent != null && sim.LotCurrent.LotId == visit.LotId && ClownSource(visit) != null)
                    return sim;
            }

            return null;
        }

        internal static void Pulse(bool allowSpawn)
        {
            if (busy)
                return;
            bool activeSpirits = sSpirits != null && sSpirits.Count > 0;
            if (!HasVisits && !activeSpirits && (!allowSpawn ||
                (EnchantmentRuntime.VisitorLots.Count == 0 && (sCooldowns == null || sCooldowns.Count == 0))))
                return;
            int version = worldVersion;
            busy = true;
            try
            {
                long now = SimClock.CurrentTicks;
                Dictionary<ulong, GameObject> clowns = new Dictionary<ulong, GameObject>();
                Dictionary<ulong, GameObject> spirits = new Dictionary<ulong, GameObject>();
                CollectSources(clowns, spirits);
                Dictionary<ulong, bool> ghostHunterJobs = null;
                for (int index = Visits.Count - 1; version == worldVersion && index >= 0; index--)
                {
                    SupernaturalVisit visit = Visits[index];
                    if (visit == null)
                    {
                        Visits.RemoveAt(index);
                        continue;
                    }

                    try
                    {
                        Sim visitor = FindVisitor(visit);
                        if (visitor == null)
                        {
                            if (visit.LivingClown && CanUseClown(visit.Description) && visit.Description.Household == Household.NpcHousehold)
                                Household.NpcHousehold.RemoveSimKeepHousehold(visit.Description);
                            Visits.RemoveAt(index);
                            continue;
                        }

                        if (!CanManage(visit, visitor))
                        {
                            ReleaseVisitor(visit, visitor);
                            if (visit.LivingClown && (visit.Faded || visit.Arriving))
                                visitor.FadeIn();
                            foreach (SupernaturalReserve reserve in Reserves)
                                if (reserve != null && !reserve.Original && reserve.Description == visitor.SimDescription)
                                    reserve.Retired = true;
                            Visits.RemoveAt(index);
                            continue;
                        }

                        bool jobActive = false;
                        if (visitor.LotCurrent != null && GameUtils.IsInstalled(ProductVersion.EP2))
                        {
                            if (ghostHunterJobs == null)
                                ghostHunterJobs = new Dictionary<ulong, bool>();
                            if (!ghostHunterJobs.TryGetValue(visitor.LotCurrent.LotId, out jobActive))
                            {
                                jobActive = HasGhostHunterJob(visitor.LotCurrent);
                                ghostHunterJobs.Add(visitor.LotCurrent.LotId, jobActive);
                            }
                        }

                        if (now >= visit.End || ClownSource(visit) == null || visitor.LotCurrent == null || visitor.LotCurrent.LotId != visit.LotId || jobActive || visit.Returning)
                        {
                            SendVisitorHome(visit, visitor, now);
                            if (version != worldVersion)
                                return;
                            if (visit.ObjectId == 0UL)
                                Visits.RemoveAt(index);
                        }
                        else
                        {
                            PrepareVisitor(visit, visitor);
                            QueueVisitorAction(visit, visitor, now);
                        }
                    }
                    catch (ResetException)
                    {
                        throw;
                    }
                    catch (Exception error)
                    {
                        JournalBootstrap.ReportOnce("Supernatural visitor upkeep for " + visit.SimId, error);
                    }
                }

                if (version != worldVersion)
                    return;
                for (int index = Cooldowns.Count - 1; index >= 0; index--)
                {
                    SupernaturalVisitCooldown cooldown = Cooldowns[index];
                    if (cooldown == null)
                    {
                        Cooldowns.RemoveAt(index);
                        continue;
                    }

                    bool present = (cooldown.Clown ? clowns : spirits).ContainsKey(cooldown.LotId);
                    if (!present) cooldown.Remaining = 0;
                    if (cooldown.Next <= now && !present)
                        Cooldowns.RemoveAt(index);
                }

                if (spirits.Count > 0 || activeSpirits)
                {
                    try { UpdateSpirits(spirits, now, allowSpawn, version); }
                    catch (ResetException) { throw; }
                    catch (Exception error) { JournalBootstrap.ReportOnce("Restless Spirits", error); }
                    if (version != worldVersion) return;
                }
                if (!allowSpawn || CountVisitors() >= SupernaturalVisitorRules.MaxClowns)
                    return;
                foreach (GameObject source in clowns.Values)
                    try
                    {
                        if (StartVisitCooldown(source.LotCurrent.LotId, now, true) == null || !RandomUtil.RandomChance(SupernaturalVisitorRules.ClownChance))
                            continue;
                        SpawnVisitor(source, now);
                        break;
                    }
                    catch (ResetException)
                    {
                        throw;
                    }
                    catch (Exception error)
                    {
                        JournalBootstrap.ReportOnce("Tragic Clown arrival", error);
                    }
            }
            catch (ResetException)
            {
                throw;
            }
            catch (Exception error)
            {
                JournalBootstrap.Report("Supernatural visitor upkeep", error);
            }
            finally
            {
                if (version == worldVersion)
                    busy = false;
            }
        }

        private static bool IsQueued(Sim sim, InteractionInstance action)
        {
            return action != null && sim.InteractionQueue != null && (sim.InteractionQueue.HasInteraction(action) || sim.InteractionQueue.IsRunning(action, false));
        }

        private static void QueueVisitorAction(SupernaturalVisit visit, Sim visitor, long now)
        {
            // Withdraw hidden arrivals when the queue times out.
            if (visit.Arriving && now >= visit.RevealBy)
            {
                SendVisitorHome(visit, visitor, now);
                return;
            }

            if (visitor.InteractionQueue == null || visitor.IsRouting || IsQueued(visitor, visit.Action))
                return;
            if (visitor.InteractionQueue.Count != 0)
            {
                visitor.InteractionQueue.CancelAllInteractions();
                if (!OwnsClown(visit, visitor, false))
                    return;
            }

            if (now < visit.NextAction && now < visit.NextMove && !visit.Arriving)
                return;
            ClownSobbing action = ClownAction(visit, visitor, false);
            if (action == null)
                return;
            action.Arrival = visit.Arriving;
            action.Cry = !action.Arrival && now >= visit.NextAction;
            action.Wander = action.Arrival || !action.Cry;
            visit.Action = action;
            if (!visitor.InteractionQueue.AddNext(action))
            {
                visit.Action = null;
            }
        }

        private static ClownSobbing ClownAction(SupernaturalVisit visit, Sim sim, bool leaving)
        {
            ClownSobbing action = new ClownSobbing.Definition().CreateInstance(sim, sim, new InteractionPriority(InteractionPriorityLevel.High), false, false) as ClownSobbing;
            if (action != null)
            {
                action.Visit = visit;
                action.Leaving = leaving;
            }

            return action;
        }

        internal static void Reveal(SupernaturalVisit visit, Sim sim)
        {
            if (!visit.Arriving || visit.Returning || !CanManage(visit, sim))
                return;
            sim.FadeIn(false, 0.2f);
            visit.Arriving = false;
        }

        internal static bool OwnsClown(SupernaturalVisit visit, Sim sim, bool leaving)
        {
            return visit != null && visit.LivingClown && visit.Visitor == sim && visit.Returning == leaving && HasVisits && Visits.Contains(visit) && CanManage(visit, sim) && (leaving || (visit.End > SimClock.CurrentTicks && sim.LotCurrent != null && sim.LotCurrent.LotId == visit.LotId && ClownSource(visit) != null));
        }

        private static void SendVisitorHome(SupernaturalVisit visit, Sim visitor, long now)
        {
            if (!CanManage(visit, visitor))
                return;
            if (!visit.Returning)
            {
                visit.Returning = true;
                if (visitor.InteractionQueue != null && visitor.InteractionQueue.Count > 0)
                    visitor.InteractionQueue.CancelAllInteractions();
                if (!OwnsClown(visit, visitor, true))
                    return;
                visit.Action = null;
                if (visit.Arriving)
                {
                    // Placement failed or the visit ended while still invisible.
                    visit.Faded = true;
                    return;
                }
            }

            if (!OwnsClown(visit, visitor, true))
                return;
            if (IsQueued(visitor, visit.Departure))
            {
                if (now < visit.ExitBy)
                    return;
                // Cancel only after releasing the old route.
                InteractionInstance stale = visit.Departure;
                visit.Departure = null;
                visitor.InteractionQueue.CancelInteraction(stale, false);
                if (!OwnsClown(visit, visitor, true))
                    return;
            }

            if (!visit.Faded)
            {
                if (visit.DepartureAttempts < 2)
                {
                    bool walk = visit.DepartureAttempts == 0 && ClownSource(visit) != null;
                    visit.DepartureAttempts++;
                    visit.ExitBy = now + Minutes(walk ? SupernaturalVisitorRules.ReturnWalkLimit : SupernaturalVisitorRules.ExitLimit);
                    if (visitor.InteractionQueue != null)
                    {
                        ClownSobbing exit = ClownAction(visit, visitor, true);
                        if (exit != null)
                        {
                            exit.WalkBack = walk;
                            visit.Departure = exit;
                            if (visitor.InteractionQueue.AddNext(exit))
                                return;
                            visit.Departure = null;
                        }
                    }

                    return;
                }

                ClownSobbing.Smoke(visitor);
                visitor.FadeOut(false, false, 0.45f);
                visit.Faded = true;
                return;
            }

            ReleaseVisitor(visit, visitor);
            if (!OwnsClown(visit, visitor, true))
                return;
            VisitSituation guest = VisitSituation.FindVisitSituationInvolvingGuest(visitor);
            if (guest != null && guest.GetType() == typeof(VisitSituation) && guest.Guest == visitor && guest.Lot != null && guest.Lot.LotId == visit.LotId)
                guest.Exit();
            if (!OwnsClown(visit, visitor, true))
                return;
            SimDescription description = visitor.SimDescription;
            visitor.RemoveFromWorld();
            if (!OwnsClown(visit, visitor, true))
                return;
            visitor.Destroy();
            if (CanUseClown(description) && description.Household == Household.NpcHousehold)
                Household.NpcHousehold.RemoveSimKeepHousehold(description);
            visit.Visitor = null;
            visit.ObjectId = 0UL;
        }

        private static SimOutfit ClownTemplate()
        {
            // The base-game human tone used by Genetics.RandomSkin. No world shape or random face.
            using (SimBuilder builder = new SimBuilder())
            {
                builder.Age = CASAgeGenderFlags.Adult;
                builder.Gender = CASAgeGenderFlags.Male;
                builder.Species = CASAgeGenderFlags.Human;
                builder.TextureSize = 1024u;
                builder.UseCompression = true;
                builder.SkinTone = new ResourceKey(16764603368953075979UL, 55867754u, 0u);
                builder.SkinToneIndex = 0.28f;
                SimDescriptionCore colors = new SimDescriptionCore();
                colors.HomeWorld = WorldName.Undefined;
                Color blond = new Color(226, 201, 154);
                colors.ActiveHairColors = new Color[]
                {
                    blond,
                    blond,
                    blond,
                    blond
                };
                colors.ActiveEyebrowColor = new Color(123, 91, 65);
                OutfitUtils.AddMissingParts(builder, OutfitCategories.Everyday, false, colors, false);
                OutfitUtils.SetAutomaticModifiers(builder);
                return new SimOutfit(builder.CacheOutfit("ArcanaVisitorClownBase"));
            }
        }

        private static bool CanUseClown(SimDescription sim)
        {
            return sim != null && sim.IsValidDescription && sim.IsHuman && sim.IsMale && sim.IsNeverSelectable && !sim.IsDead && !sim.IsGhost && sim.AssignedRole == null && sim.CreatedByService == null && sim.CreatedSim == null && (sim.Household == null || sim.Household == Household.NpcHousehold);
        }

        private static SimDescription GetClownDescription()
        {
            int version = worldVersion;
            SupernaturalReserve slot = null;
            foreach (SupernaturalReserve reserve in Reserves)
            {
                if (reserve == null || !reserve.LivingClown || reserve.Original)
                    continue;
                if (reserve.Retired)
                {
                    if (reserve.Description != null && reserve.Description.CreatedSim != null)
                        return null;
                    continue;
                }

                if (!CanUseClown(reserve.Description))
                    return null;
                if (reserve.Dressed)
                {
                    SimOutfit outfit = reserve.Description.GetOutfit(OutfitCategories.Everyday, 0);
                    if (outfit != null && outfit.IsValid)
                        return reserve.Description;
                }

                slot = reserve;
                break;
            }

            SimOutfit template = ClownTemplate();
            if (version != worldVersion)
                return null;
            if (template == null || !template.IsValid)
                return null;
            if (slot == null)
            {
                SimDescription created = new SimDescription(template);
                created.HomeWorld = GameUtils.GetCurrentWorld();
                created.AddOutfit(template, OutfitCategories.Everyday, true);
                created.FirstName = JournalText.Get("Arcana.Visitors.Clown.FirstName");
                created.LastName = JournalText.Get("Arcana.Visitors.Clown.LastName");
                created.IsNeverSelectable = true;
                created.AgingEnabled = false;
                slot = new SupernaturalReserve
                {
                    Clown = true,
                    LivingClown = true,
                    Description = created
                };
                Reserves.Add(slot);
            }

            if (!CanUseClown(slot.Description))
                return null;
            if (!DressClown(slot.Description, template, version))
                return null;
            slot.Dressed = true;
            return slot.Description;
        }

        private static bool SpawnClown(GameObject source, ulong sourceId, long now)
        {
            int version = worldVersion;
            Lot lot = source.LotCurrent;
            SimDescription description;
            description = GetClownDescription();
            if (version != worldVersion)
                return false;
            if (description == null)
                return false;
            if (!CanUseClown(description))
                return false;
            if (source.HasBeenDestroyed || source.LotCurrent != lot || ActiveSourceId(source) != sourceId)
                return false;
            SimOutfit outfit = description.GetOutfit(OutfitCategories.Everyday, 0);
            if (outfit == null || !outfit.IsValid)
                return false;
            SupernaturalVisit visit = new SupernaturalVisit
            {
                Clown = true,
                LivingClown = true,
                SourceId = sourceId,
                Description = description,
                SimId = description.SimDescriptionId,
                LotId = lot.LotId,
                End = now + Hours(SupernaturalVisitorRules.ClownHours)
            };
            List<SupernaturalVisit> owned = Visits;
            owned.Add(visit);
            bool placed = false;
            try
            {
                placed = PlaceClown(visit, source, lot, outfit, version);
            }
            finally
            {
                Sim visitor = version == worldVersion ? description.CreatedSim : null;
                if (visitor == null || visitor.HasBeenDestroyed)
                {
                    owned.Remove(visit);
                    if (version == worldVersion && CanUseClown(description) && description.Household == Household.NpcHousehold)
                        Household.NpcHousehold.RemoveSimKeepHousehold(description);
                }
                else
                {
                    visit.Visitor = visitor;
                    visit.ObjectId = visitor.ObjectId.Value;
                    if (!placed)
                        visit.End = now;
                }
            }

            if (version == worldVersion && visit.Visitor != null && CanManage(visit, visit.Visitor))
            {
                PrepareVisitor(visit, visit.Visitor);
                if (!placed || visit.End <= SimClock.CurrentTicks || ClownSource(visit) == null)
                    SendVisitorHome(visit, visit.Visitor, SimClock.CurrentTicks);
                else
                    QueueVisitorAction(visit, visit.Visitor, SimClock.CurrentTicks);
            }

            return version == worldVersion && placed && !visit.Returning && CanManage(visit, visit.Visitor);
        }

        private static bool PlaceClown(SupernaturalVisit visit, GameObject source, Lot lot, SimOutfit outfit, int version)
        {
            SimDescription description = visit.Description;
            if (description.Household == null)
                Household.NpcHousehold.Add(description);
            if (version != worldVersion)
                return false;
            if (!CanUseClown(description) || description.Household != Household.NpcHousehold)
                return false;
            if (ClownSource(visit) != source)
                return false;
            Sim visitor = description.Instantiate(Vector3.Zero, outfit.Key, false);
            if (version != worldVersion)
                return false;
            if (visitor == null)
                return false;
            visit.Visitor = visitor;
            visit.ObjectId = visitor.ObjectId.Value;
            if (!CanManage(visit, visitor))
                return false;
            visitor.SetOpacity(0f, 0f);
            visit.Arriving = true;
            visit.RevealBy = SimClock.CurrentTicks + Minutes(SupernaturalVisitorRules.EntranceLimit);
            visitor.GreetSimOnLot(lot);
            if (version != worldVersion)
                return false;
            if (!CanManage(visit, visitor) || ClownSource(visit) != source)
                return false;
            Vector3 forward = source.ForwardVector;
            Vector3 front = source.Position + forward * 0.8f;
            // Try the enchanted room first.
            for (int attempt = 0; attempt < 3; attempt++)
            {
                Sim actor = Sim.ActiveActor;
                Vector3 seed = attempt == 0 ? front : attempt == 2 && actor != null && actor.LotCurrent == lot ? actor.Position : source.Position;
                World.FindGoodLocationParams search = new World.FindGoodLocationParams(World.SnapToFloor(seed));
                if (attempt == 0)
                {
                    search.BooleanConstraints |= FindGoodLocationBooleans.StayInRoom;
                    search.RequiredRoomID = source.RoomId;
                }

                search.MaximumSearchRadius = attempt == 0 ? 4f : 8f;
                Vector3 floor, facing;
                if (!World.FindGoodLocation(visitor.ObjectId, search, out floor, out facing) || LotManager.GetLotAtPoint(floor) != lot || (attempt == 0 && World.GetRoomId(floor) != source.RoomId))
                    continue;
                // Indoor arrivals need no route from outside.
                if (version != worldVersion || !CanManage(visit, visitor) || ClownSource(visit) != source)
                    return false;
                visitor.SetPosition(floor);
                forward.y = 0f;
                visitor.SetForward(forward.LengthSqr() > 0.01f ? forward.Normalize() : facing);
                visitor.SetOpacity(0f, 0f);
                if (visitor.LotCurrent == lot && (attempt != 0 || visitor.RoomId == source.RoomId))
                    return true;
            }

            return false;
        }

        private static bool DressClown(SimDescription description, SimOutfit template, int version)
        {
            // Adult male row in EP7 transformation tuning.
            SimOutfit uniform;
            if (!GameUtils.IsInstalled(ProductVersion.EP7) || !OutfitUtils.TryGenerateSimOutfit("amTransformation_TragicClown_1", ProductVersion.EP7, out uniform))
                return false;
            SimOutfit dressed;
            using (SimBuilder builder = new SimBuilder())
                if (!OutfitUtils.TryApplyUniformToOutfit(template, uniform, (SimDescriptionCore)description, "ArcanaVisitorClown", out dressed, builder))
                    return false;
            if (version != worldVersion || !CanUseClown(description))
                return false;
            foreach (OutfitCategories category in new OutfitCategories[]
            {
                OutfitCategories.Everyday,
                OutfitCategories.Formalwear,
                OutfitCategories.Athletic,
                OutfitCategories.Sleepwear,
                OutfitCategories.Swimwear,
                OutfitCategories.Outerwear
            }

            )
            {
                description.RemoveOutfits(category, false, false);
                description.AddOutfit(dressed, category, true);
            }

            description.UpdateFromOutfit(OutfitCategories.Everyday);
            return true;
        }

        private static Sim FindVisitor(SupernaturalVisit visit)
        {
            Sim visitor = visit.Visitor;
            if (visitor == null || visitor.HasBeenDestroyed)
            {
                if (visit.ObjectId == 0UL)
                    return null;
                visitor = GlobalFunctions.ConvertGuidToObject<Sim>(new ObjectGuid(visit.ObjectId));
            }

            if (visitor == null || visitor.HasBeenDestroyed || visitor.SimDescription == null || visitor.SimDescription.SimDescriptionId != visit.SimId || (visit.Description != null && visitor.SimDescription != visit.Description))
                return null;
            visit.Visitor = visitor;
            visit.ObjectId = visitor.ObjectId.Value;
            return visitor;
        }

        private static bool CanManage(SupernaturalVisit visit, Sim visitor)
        {
            if (visit == null || visitor == null || visitor.HasBeenDestroyed || visitor.SimDescription == null)
                return false;
            if (visitor.SimDescription.SimDescriptionId != visit.SimId || visitor.SimDescription.CreatedSim != visitor || (visit.Description != null && visit.Description != visitor.SimDescription))
                return false;
            SimDescription description = visitor.SimDescription;
            if (!visit.LivingClown || description.IsDead || description.IsGhost || visitor.InteractionQueue == null || visitor.IsDying())
                return false;
            if (visitor.IsSelectable || visitor.Household == null || visitor.Household != Household.NpcHousehold)
                return false;
            if (visitor.IsPerformingAService || description.HasActiveRole)
                return false;
            if ((description != visit.Description || description.CreatedByService != null || description.AssignedRole != null || !description.IsNeverSelectable))
                return false;
            if (visitor.Autonomy != null && visitor.Autonomy.SituationComponent != null)
                foreach (Situation situation in visitor.Autonomy.SituationComponent.Situations)
                {
                    // Residential lots add a guest situation automatically.
                    VisitSituation guest = situation as VisitSituation;
                    if (visit.LivingClown && guest != null && guest.GetType() == typeof(VisitSituation) && guest.Guest == visitor && guest.Lot != null && guest.Lot.LotId == visit.LotId)
                        continue;
                    return false;
                }

            return true;
        }

        private static void PrepareVisitor(SupernaturalVisit visit, Sim visitor)
        {
            if (!visit.MetaSaved && visitor.Autonomy != null)
            {
                visit.MetaWasAllowed = visitor.Autonomy.AllowedToRunMetaAutonomy;
                visit.MetaSaved = true;
            }

            if (visitor.Autonomy != null && visitor.Autonomy.AllowedToRunMetaAutonomy)
                visitor.Autonomy.AllowedToRunMetaAutonomy = false;
            if (visitor.Autonomy != null && (!visit.LocalAutonomyOwned || !visitor.Autonomy.AutonomyDisabled))
            {
                visitor.Autonomy.IncrementAutonomyDisabled();
                visit.LocalAutonomyOwned = true;
                if (!visitor.IsRouting && visitor.InteractionQueue != null && visitor.InteractionQueue.Count != 0 && !IsQueued(visitor, visit.Action))
                    visitor.InteractionQueue.CancelAllInteractions();
            }

            if (visit.LivingClown)
            {
                VisitSituation guest = VisitSituation.FindVisitSituationInvolvingGuest(visitor);
                if (guest != null && guest.GetType() == typeof(VisitSituation) && guest.Guest == visitor && guest.Lot != null && guest.Lot.LotId == visit.LotId)
                {
                    if (visit.NativeClownVisit != guest)
                    {
                        visit.NativeClownVisit = guest;
                        visit.NativeStayWasAllowed = guest.AllowedToStayOver;
                        VisitSituation.SetVisitToGreeted(visitor);
                    }

                    if (!guest.SituationExited && !guest.AllowedToStayOver)
                        guest.AllowedToStayOver = true;
                }

                // EA's Downtrodden moodlet uses this walk; request only for our visitor.
                if (GameUtils.IsInstalled(ProductVersion.EP3) && visitor.SimRoutingComponent != null)
                {
                    if (!visitor.SimRoutingComponent.IsWalkStyleRequested(Sim.WalkStyle.WalkOfShameWalk))
                        visit.SadWalkOwned = visitor.RequestWalkStyle(Sim.WalkStyle.WalkOfShameWalk);
                }
            }

            if (!visit.PieSaved)
            {
                visit.PieWasDisabled = visitor.DisablePieMenuOnSim;
                visit.PieSaved = true;
            }

            if (!visitor.DisablePieMenuOnSim)
                visitor.DisablePieMenuOnSim = true;
            if (!visit.SocialLockOwned || visitor.CanBeSocializedWith)
            {
                visitor.DisableSocialsOnSim();
                visit.SocialLockOwned = true;
            }

            SadFace(visitor);
        }

        internal static void SadFace(Sim sim)
        {
            if (sim.IdleManager != null && sim.IdleManager.FacialIdleStateMachineClient != null)
                sim.IdleManager.RequestFacialIdleState("FacialSad");
        }

        private static void ReleaseVisitor(SupernaturalVisit visit, Sim visitor)
        {
            if (visitor == null || visitor.HasBeenDestroyed || visitor.InteractionQueue == null || visitor.IsDying())
                return;
            if (visit.Action != null && visitor.InteractionQueue != null && visitor.InteractionQueue.HasInteraction(visit.Action))
                visitor.InteractionQueue.CancelInteraction(visit.Action, false);
            visit.Action = null;
            if (visit.Departure != null && visitor.InteractionQueue != null && visitor.InteractionQueue.HasInteraction(visit.Departure))
                visitor.InteractionQueue.CancelInteraction(visit.Departure, false);
            visit.Departure = null;
            if (visit.SadWalkOwned)
            {
                visitor.UnrequestWalkStyle(Sim.WalkStyle.WalkOfShameWalk);
                visit.SadWalkOwned = false;
            }

            if (visit.LivingClown && visitor.BuffManager != null)
            {
                BuffNames misery = FairyMoodlets.Id("ClownMisery");
                BuffInstance buff = visitor.BuffManager.GetElement(misery);
                if (buff != null && buff.BuffOrigin == FairyMoodlets.Source(misery))
                    visitor.BuffManager.RemoveElement(misery);
            }

            if (visit.LivingClown && visitor.IdleManager != null && visitor.IdleManager.FacialIdleStateMachineClient != null && visitor.IdleManager.FacialIdleStateMachineCurrentState == "FacialSad")
                visitor.IdleManager.StopFacialIdle(true);
            if (visit.NativeClownVisit != null && visit.NativeClownVisit.AllowedToStayOver != visit.NativeStayWasAllowed && VisitSituation.FindVisitSituationInvolvingGuest(visitor) == visit.NativeClownVisit)
                visit.NativeClownVisit.AllowedToStayOver = visit.NativeStayWasAllowed;
            visit.NativeClownVisit = null;
            if (visit.MetaSaved && visitor.Autonomy != null && !visitor.Autonomy.AllowedToRunMetaAutonomy)
                visitor.Autonomy.AllowedToRunMetaAutonomy = visit.MetaWasAllowed;
            if (visit.LocalAutonomyOwned && visitor.Autonomy != null && visitor.Autonomy.AutonomyDisabled)
                visitor.Autonomy.DecrementAutonomyDisabled();
            if (visit.SocialLockOwned)
                visitor.EnableSocialsOnSim();
            if (visit.PieSaved && visitor.DisablePieMenuOnSim != visit.PieWasDisabled)
                visitor.DisablePieMenuOnSim = visit.PieWasDisabled;
            visit.MetaSaved = visit.LocalAutonomyOwned = visit.SocialLockOwned = visit.PieSaved = false;
        }

        private static bool HasGhostHunterJob(Lot lot)
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP2))
                return false;
            foreach (Sim sim in lot.GetSims())
                if (sim != null && sim.OccupationAsActiveCareer is GhostHunter && sim.OccupationAsActiveCareer.CurrentJob != null)
                {
                    if (JobLot == null)
                        throw new MissingMemberException("Job.Lot");
                    if (JobLot.GetValue(sim.OccupationAsActiveCareer.CurrentJob, null) == lot)
                        return true;
                }

            return false;
        }
    }

    internal static class SupernaturalVisitorRules
    {
        internal static bool IsNight(float hour) { return hour >= 21f || hour < 6f; }

        internal static float SpiritDuration(float hour, float rolledHours)
        {
            if (!IsNight(hour)) return 0f;
            return Math.Min(rolledHours, hour >= 21f ? 30f - hour : 6f - hour);
        }

        internal const float SadRadius = 10f;
        internal const float ClownChance = 20f, ClownInterval = 24f, ClownHours = 3f;
        internal const int MaxClowns = 1;
        internal const float EntranceLimit = 15f, ReturnWalkLimit = 20f, ExitLimit = 10f;
        internal const float ClownCryMinMinutes = 15f, ClownCryMaxMinutes = 25f;
    }

    [Persistable]
    internal sealed class SupernaturalVisit
    {
        internal ulong SimId, ObjectId, LotId;
        internal bool Clown, LivingClown;
        internal bool LocalAutonomyOwned, SocialLockOwned, PieSaved, PieWasDisabled;
        internal bool SadWalkOwned;
        internal ulong SourceId;
        internal long NextMove, RevealBy;
        internal long ExitBy;
        internal int DepartureAttempts;
        internal int NextClip;
        internal bool Faded, Arriving;
        internal VisitSituation NativeClownVisit;
        internal bool NativeStayWasAllowed;
        internal long End;
        internal Sim Visitor;
        internal SimDescription Description;
        internal bool MetaSaved, MetaWasAllowed;
        internal long NextAction;
        internal bool Returning;
        internal InteractionInstance Action, Departure;
    }

    [Persistable]
    internal sealed class SupernaturalVisitCooldown
    {
        internal ulong LotId;
        internal bool Clown, SpiritWave;
        internal int Remaining;
        internal long NextArrival;
        internal long Next;
    }

    [Persistable]
    internal sealed class SupernaturalReserve
    {
        internal SimDescription Description;
        internal bool Clown, Original = false, Retired, LivingClown;
        internal bool Dressed;
    }
}
