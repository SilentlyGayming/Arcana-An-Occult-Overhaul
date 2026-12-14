namespace Arcana
{
    using global::System;
    using global::System.Collections.Generic;
    using global::System.Reflection;
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.Controllers;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.EventSystem;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Objects;
    using global::Sims3.Gameplay.Objects.CookingObjects;
    using global::Sims3.Gameplay.Skills;
    using global::Sims3.Gameplay.Socializing;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;
    using global::Sims3.UI.Hud;

    // Every gameplay number for the completed enchantments lives here.
    internal static class EnchantmentTuning
    {
        internal const string Fire = "household_playing_with_fire";
        internal const string SteadyHands = "inventory_steady_hands";
        internal const string Vigor = "inventory_vigor";
        internal const string BetterTogether = "inventory_better_together";
        internal const string Moonbound = "inventory_moonbound";
        internal const string Daywalker = "inventory_daywalker";
        internal const string Health = "inventory_picture_of_health";
        internal const string HexProof = "inventory_hex_proof";
        internal const string SecondChance = "inventory_second_chance";

        // Playing with Fire: one hourly roll once the cooldown has passed.
        internal const float FireHourlyChance = 4f;
        internal const float FireCooldownHours = 24f;
        internal const float FireMinimumDistance = 1f;
        internal const float FireMaximumDistance = 2.5f;

        internal const float SteadyHandsChance = 25f;

        internal const float VigorFightChance = 25f;
        internal const float VigorFatigueFactor = 0.75f;
        internal const float VigorEscapeHours = 24f;
        internal const string VigorEscapeTimer = "enchant.vigor.escape";

        internal const float HexResistance = 75f;
        internal const float HealthResistance = 25f;

        // Occultist's Bane: symbolic journal modifiers; effective values are clamped to zero.
        internal const float BaneAccuracy = -1000f;
        internal const float BaneRegeneration = -10f;

        // Per-Sim timers that travel with the Sim.
        internal static readonly string[] TravelTimers = { "enchant.homeward", VigorEscapeTimer,
            HealthWard.PassedKey, HealthWard.GermyKey, HealthWard.AllergyKey };
    }

    internal static class EnchantmentNative
    {
        [PersistableStatic] private static Dictionary<ulong, long> sFireNext;
        [PersistableStatic] private static Dictionary<ulong, bool> sDaywalker;

        private static EventListener cooked, fullMoon;

        internal static Dictionary<ulong, long> FireNext
        {
            get { if (sFireNext == null) sFireNext = WorldStateOwnership.Own("enchantFire", new Dictionary<ulong, long>()); return sFireNext; }
        }

        internal static Dictionary<ulong, bool> DaywalkerOwned
        {
            get { if (sDaywalker == null) sDaywalker = WorldStateOwnership.Own("enchantDaywalker", new Dictionary<ulong, bool>()); return sDaywalker; }
        }

        internal static void Start()
        {
            Stop();
            cooked = EventTracker.AddListener(EventTypeId.kCookedMeal, SteadyHands.OnCooked);
            fullMoon = EventTracker.AddListener(EventTypeId.kFullMoonTransformation, MoonboundWatch.OnFullMoon);
            JournalBootstrap.TryRun("Binding Enchanted Vigor fights", VigorFight.Install);
            if (ArcanaEvents.On) ArcanaEvents.Write("enchant", "native.start", 0L, "fight", VigorFight.Installed);
        }

        internal static void Stop()
        {
            MagicLifecycle.RemoveListener(ref cooked);
            MagicLifecycle.RemoveListener(ref fullMoon);
            JournalBootstrap.TryRun("Releasing Enchanted Vigor fights", VigorFight.Restore);
            HexWard.Clear();
            SteadyHands.Clear();
            MoonboundWatch.Clear();
            HealthWard.Clear();
        }

        // Called from the enchantment pulse after carried and placed effects were collected.
        internal static void Pulse(Dictionary<ulong, Sim> carriers)
        {
            JournalBootstrap.TryRun("Playing with Fire", FireCharm.Pulse);
            JournalBootstrap.TryRun("Daywalker", DaywalkerSun.Pulse);
            JournalBootstrap.TryRun("Picture of Health", delegate { HealthWard.Pulse(carriers); });
            JournalBootstrap.TryRun("Moonbound", delegate { MoonboundWatch.Pulse(carriers); });
        }

        internal static void Install(Sim sim)
        {
            if (sim == null || sim.HasBeenDestroyed || sim.Interactions == null) return;
            Add(sim, EnchantedEscape.Singleton);
            Add(sim, MoonboundHowl.Singleton);
            Add(sim, MoonboundHunt.SoloSingleton);
            Add(sim, MoonboundHunt.PackSingleton);
        }

        private static void Add(Sim sim, InteractionDefinition definition)
        {
            foreach (InteractionObjectPair pair in sim.Interactions)
                if (pair != null && pair.InteractionDefinition == definition) return;
            sim.AddInteraction(definition, true);
        }

        internal static void Tell(Sim sim, string text)
        {
            if (sim != null && !sim.HasBeenDestroyed)
                sim.ShowTNSIfSelectable(text, Sims3.UI.StyledNotification.NotificationStyle.kGameMessagePositive, sim.ObjectId);
        }

        internal static Sim SimFor(ulong id)
        {
            SimDescription description = SimDescription.Find(id);
            Sim sim = description == null ? null : description.CreatedSim;
            return sim == null || sim.HasBeenDestroyed || sim.SimDescription == null ? null : sim;
        }

        internal static void OnBuff(Sim sim, Event args)
        {
            HealthWard.OnBuff(sim, args);
            MoonboundWatch.OnBuff(sim);
        }

        internal static void ReconcileWorld(bool transitioning)
        {
            WorldStateOwnership.Reconcile("enchantFire", ref sFireNext, transitioning);
            WorldStateOwnership.Reconcile("enchantDaywalker", ref sDaywalker, transitioning);
        }

        internal static void ClearSaved()
        {
            sFireNext = null;
            sDaywalker = null;
        }
    }

    // Resolves resistance once per cast and recipient, however many native stages ask.
    internal static class HexWard
    {
        private sealed class Roll
        {
            internal object Cast;
            internal bool Resisted;
            internal long Expires;
        }

        private static readonly Dictionary<string, Roll> rolls = new Dictionary<string, Roll>();

        internal static bool Carries(Sim target)
        {
            return target != null && target.SimDescription != null && EnchantmentRuntime.HasContext
                && EnchantmentRuntime.Carried(target, EnchantmentTuning.HexProof) != null;
        }

        internal static bool Resists(Sim actor, Sim target, object cast)
        {
            if (!Carries(target)) return false;
            long now = SimClock.CurrentTicks;
            string key = (actor == null || actor.SimDescription == null ? 0UL : actor.SimDescription.SimDescriptionId).ToString("x")
                + ":" + target.SimDescription.SimDescriptionId.ToString("x");
            Roll roll;
            if (rolls.TryGetValue(key, out roll) && roll.Expires > now && Same(actor, roll.Cast, cast))
            {
                if (cast != null) roll.Cast = cast;
                return roll.Resisted;
            }
            Prune(now);
            roll = new Roll();
            roll.Cast = cast;
            roll.Resisted = RandomUtil.RandomChance(EnchantmentTuning.HexResistance);
            roll.Expires = now + SimClock.ConvertToTicks(30f, TimeUnit.Minutes);
            rolls[key] = roll;
            if (ArcanaEvents.On)
                ArcanaEvents.Write("hex", roll.Resisted ? "hex.resisted" : "hex.landed", ArcanaEvents.NewId(),
                    "caster", ArcanaEvents.Who(actor), "target", ArcanaEvents.Who(target), "cast", cast == null ? "none" : cast.GetType().Name);
            if (roll.Resisted) EnchantmentNative.Tell(target, JournalText.Format("Arcana.Enchant.HexProof.Resisted", target.SimDescription.FirstName));
            return roll.Resisted;
        }

        // The wrapper and the native interaction it runs are one cast; anything else is a new cast.
        private static bool Same(Sim actor, object previous, object current)
        {
            if (object.ReferenceEquals(previous, current)) return true;
            InteractionInstance a = previous as InteractionInstance, b = current as InteractionInstance;
            if (a == null || b == null) return false;
            if (object.ReferenceEquals(a.LinkedInteractionInstance, b) || object.ReferenceEquals(b.LinkedInteractionInstance, a)) return true;
            // The interaction that rolled is still running and a native stage it started asks again.
            InteractionInstance head = actor == null ? null : actor.CurrentInteraction;
            return head != null && object.ReferenceEquals(a, head) && !object.ReferenceEquals(b, head);
        }

        private static void Prune(long now)
        {
            if (rolls.Count < 32) return;
            foreach (string key in new List<string>(rolls.Keys))
                if (rolls[key].Expires <= now) rolls.Remove(key);
        }

        internal static void Clear() { rolls.Clear(); }
    }

    internal static class FireCharm
    {
        internal static void Pulse()
        {
            Dictionary<ulong, long> next = EnchantmentNative.FireNext;
            if (next.Count == 0 && EnchantmentRuntime.Placed.Count == 0) return;
            Dictionary<ulong, bool> live = new Dictionary<ulong, bool>();
            long now = SimClock.CurrentTicks;
            foreach (List<EnchantmentRecord> lot in new List<List<EnchantmentRecord>>(EnchantmentRuntime.Placed.Values))
            {
                foreach (EnchantmentRecord record in lot)
                {
                    if (record.Recipe != EnchantmentTuning.Fire || !EnchantmentRuntime.IsLive(record)) continue;
                    live[record.Id] = true;
                    long due;
                    if (!next.TryGetValue(record.Id, out due)) { next[record.Id] = now + SimClock.ConvertToTicks(1f, TimeUnit.Hours); continue; }
                    if (due > now) continue;
                    GameObject obj = EnchantmentRuntime.Resolve(record);
                    if (!EnchantmentRuntime.IsPlaced(obj) || EnchantmentRuntime.BaneOn(obj.LotCurrent)) continue;
                    next[record.Id] = now + SimClock.ConvertToTicks(1f, TimeUnit.Hours);
                    if (!Eligible(obj.LotCurrent) || !RandomUtil.RandomChance(EnchantmentTuning.FireHourlyChance)) continue;
                    if (Ignite(obj, record))
                        next[record.Id] = now + SimClock.ConvertToTicks(EnchantmentTuning.FireCooldownHours, TimeUnit.Hours);
                }
            }
            foreach (ulong id in new List<ulong>(next.Keys))
                if (!live.ContainsKey(id)) next.Remove(id);
        }

        private static bool Eligible(Lot lot)
        {
            if (lot == null || lot.IsWorldLot || lot.FireManager == null || !lot.FireManager.NoFire) return false;
            Household household = Household.ActiveHousehold;
            if (household == null || lot != household.LotHome) return false;
            foreach (Sim sim in lot.GetSims())
                if (sim != null && sim.Household == household) return true;
            return false;
        }

        private static bool Ignite(GameObject obj, EnchantmentRecord record)
        {
            Lot lot = obj.LotCurrent;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                float angle = RandomUtil.GetFloat(0f, (float)(Math.PI * 2.0));
                float distance = RandomUtil.GetFloat(EnchantmentTuning.FireMinimumDistance, EnchantmentTuning.FireMaximumDistance);
                Vector3 position = obj.Position;
                position.x += (float)Math.Cos(angle) * distance;
                position.z += (float)Math.Sin(angle) * distance;
                LotLocation location = LotLocation.Invalid;
                ulong lotId = World.GetLotLocation(position, ref location);
                if (lotId != lot.LotId || location.mLevel != obj.Level || lot.FireManager.HasFire(location)) continue;
                Fire fire = FireManager.AddFire(position, false);
                if (fire == null) continue;
                if (ArcanaEvents.On)
                    ArcanaEvents.Write("enchant", "fire.started", ArcanaEvents.NewId(), "record", record.Id.ToString("x"), "object", ArcanaEvents.What(obj), "lot", lot.LotId.ToString("x"));
                return true;
            }
            return false;
        }
    }

    // Supported creations: prepared meals. Paintings, sculptures and inventions tie quality to
    // value and are not changed.
    internal static class SteadyHands
    {
        private static readonly Dictionary<ulong, bool> handled = new Dictionary<ulong, bool>();

        internal static ListenerAction OnCooked(Event args)
        {
            try
            {
                Sim cook = args.Actor as Sim;
                PreparedFood dish = args.TargetObject as PreparedFood;
                if (cook == null || dish == null || dish.HasBeenDestroyed || !EnchantmentRuntime.HasContext) return ListenerAction.Keep;
                ulong id = dish.ObjectId.Value;
                if (handled.ContainsKey(id)) return ListenerAction.Keep;
                handled[id] = true;
                if (handled.Count > 256) handled.Clear();
                if (EnchantmentRuntime.Carried(cook, EnchantmentTuning.SteadyHands) == null) return ListenerAction.Keep;
                CookingProcess process = dish.CookingProcess;
                if (process == null || process.Quality >= Quality.Perfect || process.Quality < Quality.Neutral) return ListenerAction.Keep;
                bool improved = RandomUtil.RandomChance(EnchantmentTuning.SteadyHandsChance);
                if (improved) process.Quality = process.Quality + 1;
                if (ArcanaEvents.On)
                    ArcanaEvents.Write("enchant", improved ? "steady.improved" : "steady.unchanged", ArcanaEvents.NewId(),
                        "cook", ArcanaEvents.Who(cook), "dish", ArcanaEvents.What(dish), "quality", process.Quality);
            }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Steady Hands", error); }
            return ListenerAction.Keep;
        }

        internal static void Clear() { handled.Clear(); }
    }

    // Wraps the native fight decision for the three human fight socials and restores it on stop.
    public static class VigorFight
    {
        private static readonly FieldInfo RulesField = typeof(SocialRuleRHS).GetField("sDictionary", BindingFlags.Static | BindingFlags.NonPublic);
        private static readonly FieldInfo BeforeField = typeof(SocialRuleRHS).GetField("mProceduralEffectBeforeUpdate", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly MethodInfo Native = typeof(SocialCallback).GetMethod("DecideWinnerOfFight", BindingFlags.Static | BindingFlags.Public);
        private static readonly MethodInfo Wrapper = typeof(VigorFight).GetMethod("DecideWinnerOfFight", BindingFlags.Static | BindingFlags.Public);
        private static readonly string[] Socials = { "Fight!", "Fight Beat Up For Info", "Force Fight!" };
        private static readonly List<SocialRuleRHS> swapped = new List<SocialRuleRHS>();
        private static SocialRuleRHS.ProceduralEffectDelegate original;

        internal static bool Installed { get { return swapped.Count > 0; } }

        internal static void Install()
        {
            Restore();
            if (RulesField == null || BeforeField == null || Native == null || Wrapper == null) return;
            original = (SocialRuleRHS.ProceduralEffectDelegate)Delegate.CreateDelegate(typeof(SocialRuleRHS.ProceduralEffectDelegate), Native);
            foreach (string social in Socials)
            {
                List<SocialRuleRHS> rules = SocialRuleRHS.Get(social);
                if (rules == null) continue;
                foreach (SocialRuleRHS rule in rules)
                {
                    if (rule == null || !object.Equals(BeforeField.GetValue(rule), Native)) continue;
                    BeforeField.SetValue(rule, Wrapper);
                    swapped.Add(rule);
                }
            }
        }

        internal static void Restore()
        {
            foreach (SocialRuleRHS rule in swapped)
                if (rule != null && object.Equals(BeforeField.GetValue(rule), Wrapper)) BeforeField.SetValue(rule, Native);
            swapped.Clear();
        }

        public static void DecideWinnerOfFight(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
        {
            if (original != null) original(actor, target, interaction, topic, i);
            else SocialCallback.DecideWinnerOfFight(actor, target, interaction, topic, i);
            SocialInteractionA social = i as SocialInteractionA;
            if (social == null || actor == null || target == null) return;
            try
            {
                if (actor.SimDescription.IsBonehilda || target.SimDescription.IsBonehilda) return;
                bool actorCharm = EnchantmentRuntime.HasContext && EnchantmentRuntime.Carried(actor, EnchantmentTuning.Vigor) != null;
                bool targetCharm = EnchantmentRuntime.HasContext && EnchantmentRuntime.Carried(target, EnchantmentTuning.Vigor) != null;
                if (actorCharm == targetCharm) return;
                bool before = social.ActorWinsFight;
                if (actorCharm && !before && RandomUtil.RandomChance(EnchantmentTuning.VigorFightChance)) social.ActorWinsFight = true;
                else if (targetCharm && before && RandomUtil.RandomChance(EnchantmentTuning.VigorFightChance)) social.ActorWinsFight = false;
                if (ArcanaEvents.On)
                    ArcanaEvents.Write("enchant", "vigor.fight", ArcanaEvents.NewId(), "actor", ArcanaEvents.Who(actor), "target", ArcanaEvents.Who(target),
                        "before", before, "after", social.ActorWinsFight);
            }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Enchanted Vigor fight", error); }
        }
    }

    // A once-a-day magical escape using the native Escape Dust presentation.
    public sealed class EnchantedEscape : Interaction<Sim, Sim>
    {
        public static readonly InteractionDefinition Singleton = new Definition();
        [Persistable(false)] private bool hidden;

        internal static string Blocked(Sim sim)
        {
            if (sim == null || sim.SimDescription == null || !EnchantmentRuntime.HasContext) return "";
            if (!GameUtils.IsInstalled(ProductVersion.EP1) || !sim.SimDescription.ChildOrAbove) return "";
            if (EnchantmentRuntime.Carried(sim, EnchantmentTuning.Vigor) == null) return "";
            Lot lot = sim.LotCurrent;
            if (lot == null || lot == sim.LotHome || lot.CommercialLotSubType == CommercialLotSubType.kEP1_BaseCamp) return "";
            SpellKnowledgeSkill state = SpellKnowledge.Read(sim.SimDescription, false);
            long ready = state == null ? 0L : state.Timer(EnchantmentTuning.VigorEscapeTimer);
            return ready > SimClock.CurrentTicks
                ? JournalText.Format("Arcana.Enchant.Vigor.Escape.Cooldown", FairyAbilityRules.TimeLeft(ready - SimClock.CurrentTicks)) : null;
        }

        protected override bool Run()
        {
            if (Actor != Target || Blocked(Actor) != null) return false;
            Vector3 position, forward;
            if (!Actor.AttemptToFindSafeLocation(true, out position, out forward)) return false;
            if (!Actor.CaregiverCheck()) return false;
            Vector3 start = Actor.Position;
            long correlation = ArcanaEvents.On ? ArcanaEvents.NewId() : 0L;
            StandardEntry();
            EnterStateMachine("EscapeDust", "Enter", "x");
            AddOneShotScriptEventHandler(100u, Hide);
            AddOneShotScriptEventHandler(101u, Show);
            SetParameter("IsMirrored", Actor.GetObjectInRightHand() != null);
            BeginCommodityUpdates();
            AnimateSimNoYield("Escape");
            DoLoop(ExitReason.Finished);
            if (!hidden)
            {
                EndCommodityUpdates(false);
                AnimateSim("Exit");
                StandardExit();
                return false;
            }
            if (TombRoomManager.IsObjectInATombRoom(Actor)) EventTracker.SendEvent(EventTypeId.kEvacuatedTomb, Actor);
            Terrain.Teleport(Actor, position, null, true, false, false, false, false);
            Vector3 moved = Actor.Position - start;
            bool confirmed = moved.x * moved.x + moved.y * moved.y + moved.z * moved.z > 1f;
            if (confirmed)
            {
                SpellKnowledgeSkill state = SpellKnowledge.Read(Actor.SimDescription, true);
                if (state != null) state.SetTimer(EnchantmentTuning.VigorEscapeTimer, SimClock.CurrentTicks + SimClock.ConvertToTicks(EnchantmentTuning.VigorEscapeHours, TimeUnit.Hours));
            }
            if (ArcanaEvents.On) ArcanaEvents.Write("enchant", "vigor.escape", correlation, "sim", ArcanaEvents.Who(Actor), "moved", confirmed);
            AnimateSim("Appear");
            EndCommodityUpdates(true);
            AnimateSim("Exit");
            StandardExit();
            return true;
        }

        private void Hide(StateMachineClient sender, IEvent evt)
        {
            hidden = true;
            Actor.SetOpacity(0f, 0.3f);
            Actor.AddExitReason(ExitReason.Finished);
        }

        private void Show(StateMachineClient sender, IEvent evt)
        {
            Actor.SetOpacity(1f, 0.3f);
        }

        public override void Cleanup()
        {
            try { if (Actor != null && !Actor.HasBeenDestroyed) Actor.SetOpacity(1f, 0.3f); }
            finally { base.Cleanup(); }
        }

        public sealed class Definition : InteractionDefinition<Sim, Sim, EnchantedEscape>, IHasTraitIcon, IHasMenuPathIcon
        {
            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair)
            { return JournalText.Get("Arcana.Enchant.Vigor.Escape"); }
            public ResourceKey GetTraitIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }
            public ResourceKey GetPathIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }

            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                if (autonomous || actor != target || actor == null) return false;
                string reason = Blocked(actor);
                if (reason == null) return true;
                if (reason.Length > 0) tooltip = InteractionInstance.CreateTooltipCallback(reason);
                return false;
            }
        }
    }

    internal static class MoonboundWatch
    {
        private static readonly FieldInfo FullMoonAlarm = typeof(OccultWerewolf).GetField("mWerewolfFullMoonAlarm", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo CheckInterval = typeof(OccultWerewolf).GetField("sCheckFullMoonInterval", BindingFlags.Static | BindingFlags.NonPublic);
        private static readonly MethodInfo OnFullMoonMethod = typeof(OccultWerewolf).GetMethod("OnFullMoon", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly Dictionary<ulong, bool> suppressed = new Dictionary<ulong, bool>();
        private static readonly Dictionary<ulong, long> notified = new Dictionary<ulong, long>();

        internal static bool Carrier(Sim sim)
        {
            return sim != null && sim.SimDescription != null && sim.SimDescription.IsWerewolf && EnchantmentRuntime.HasContext
                && EnchantmentRuntime.Carried(sim, EnchantmentTuning.Moonbound) != null;
        }

        internal static bool HumanForm(Sim sim)
        {
            return Carrier(sim) && sim.BuffManager != null && !sim.BuffManager.HasElement(BuffNames.Werewolf)
                && sim.SimDescription.TeenOrAbove && !sim.SimDescription.IsPet;
        }

        private static OccultWerewolf Occult(Sim sim)
        {
            return sim.OccultManager == null ? null : sim.OccultManager.GetOccultType(OccultTypes.Werewolf) as OccultWerewolf;
        }

        internal static void Pulse(Dictionary<ulong, Sim> carriers)
        {
            foreach (Sim sim in carriers.Values)
            {
                if (!Carrier(sim)) continue;
                OccultWerewolf occult = Occult(sim);
                if (occult == null || FullMoonAlarm == null) continue;
                AlarmHandle handle = (AlarmHandle)FullMoonAlarm.GetValue(occult);
                if (handle != AlarmHandle.kInvalidHandle)
                {
                    sim.RemoveAlarm(handle);
                    FullMoonAlarm.SetValue(occult, AlarmHandle.kInvalidHandle);
                    suppressed[sim.SimDescription.SimDescriptionId] = true;
                    Announce(sim);
                }
                ReleaseFeral(sim);
            }
            foreach (ulong id in new List<ulong>(suppressed.Keys))
            {
                Sim sim = EnchantmentNative.SimFor(id);
                if (sim != null && Carrier(sim)) continue;
                suppressed.Remove(id);
                if (sim != null && World.GetLunarPhase() == 0 && SimClock.IsNightTime()) Resume(sim);
            }
        }

        // Charm removed during a full-moon night: give the native check back to the Sim.
        private static void Resume(Sim sim)
        {
            OccultWerewolf occult = Occult(sim);
            if (occult == null || FullMoonAlarm == null || OnFullMoonMethod == null) return;
            if ((AlarmHandle)FullMoonAlarm.GetValue(occult) != AlarmHandle.kInvalidHandle) return;
            AlarmTimerCallback callback = (AlarmTimerCallback)Delegate.CreateDelegate(typeof(AlarmTimerCallback), occult, OnFullMoonMethod);
            float interval = CheckInterval == null ? 5f : (float)CheckInterval.GetValue(null);
            AlarmHandle handle = sim.AddAlarmRepeating(interval, TimeUnit.Minutes, callback, sim.Name + "'s Werewolf Alarm - FullMoon", AlarmType.NeverPersisted);
            FullMoonAlarm.SetValue(occult, handle);
        }

        internal static ListenerAction OnFullMoon(Event args)
        {
            try
            {
                Sim sim = args.Actor as Sim;
                if (!Carrier(sim) || sim.InteractionQueue == null) return ListenerAction.Keep;
                foreach (InteractionInstance queued in new List<InteractionInstance>(sim.InteractionQueue.InteractionList))
                {
                    OccultWerewolf.TransformationToWerewolf change = queued as OccultWerewolf.TransformationToWerewolf;
                    if (change != null && change.FeralChange) sim.InteractionQueue.CancelInteraction(change, false);
                }
                Announce(sim);
                if (ArcanaEvents.On) ArcanaEvents.Write("enchant", "moonbound.prevented", ArcanaEvents.NewId(), "sim", ArcanaEvents.Who(sim));
            }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Moonbound", error); }
            return ListenerAction.Keep;
        }

        internal static void OnBuff(Sim sim)
        {
            if (sim.BuffManager.HasElement(BuffNames.FeralChange) && Carrier(sim))
                JournalBootstrap.RunLater(delegate { if (!sim.HasBeenDestroyed && sim.BuffManager != null) ReleaseFeral(sim); });
        }

        // Only the full moon's feral pull is lifted; a feral change the Sim chose stays.
        private static void ReleaseFeral(Sim sim)
        {
            BuffInstance feral = sim.BuffManager == null ? null : sim.BuffManager.GetElement(BuffNames.FeralChange);
            if (feral != null && feral.BuffOrigin == Origin.FromFullMoon) sim.BuffManager.RemoveElement(BuffNames.FeralChange);
        }

        private static void Announce(Sim sim)
        {
            ulong id = sim.SimDescription.SimDescriptionId;
            long last;
            long day = SimClock.CurrentTicks / SimClock.ConvertToTicks(12f, TimeUnit.Hours);
            if (notified.TryGetValue(id, out last) && last == day) return;
            notified[id] = day;
            EnchantmentNative.Tell(sim, JournalText.Format("Arcana.Enchant.Moonbound.Resisted", sim.SimDescription.FirstName));
        }

        internal static void Clear()
        {
            foreach (ulong id in new List<ulong>(suppressed.Keys))
            {
                Sim sim = EnchantmentNative.SimFor(id);
                try { if (sim != null && World.GetLunarPhase() == 0 && SimClock.IsNightTime()) Resume(sim); }
                catch (ResetException) { throw; }
                catch (Exception error) { JournalBootstrap.ReportOnce("Moonbound release", error); }
            }
            suppressed.Clear();
            notified.Clear();
        }
    }

    public sealed class MoonboundHowl : ImmediateInteraction<Sim, Sim>
    {
        public static readonly InteractionDefinition Singleton = new Definition();

        protected override bool Run()
        {
            if (Actor != Target || !MoonboundWatch.HumanForm(Actor) || !SimClock.IsNightTime()) return false;
            InteractionInstance howl = OccultWerewolf.HowlAtTheMoon.Singleton.CreateInstance(Actor, Actor, GetPriority(), false, true);
            return howl != null && Actor.InteractionQueue.AddNext(howl);
        }

        public sealed class Definition : ImmediateInteractionDefinition<Sim, Sim, MoonboundHowl>, IHasTraitIcon, IHasMenuPathIcon
        {
            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair)
            { return JournalText.Get("Arcana.Enchant.Moonbound.Howl"); }
            public ResourceKey GetTraitIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }
            public ResourceKey GetPathIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }
            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                if (autonomous || actor != target || !MoonboundWatch.HumanForm(actor)) return false;
                if (actor.SkillManager == null || !actor.SkillManager.HasElement(SkillNames.Lycanthropy)) return false;
                if (SimClock.IsNightTime()) return true;
                tooltip = InteractionInstance.CreateTooltipCallback(JournalText.Get("Arcana.Enchant.Moonbound.NightOnly"));
                return false;
            }
        }
    }

    public sealed class MoonboundHunt : ImmediateInteraction<Sim, Sim>
    {
        public static readonly InteractionDefinition SoloSingleton = new Definition(false);
        public static readonly InteractionDefinition PackSingleton = new Definition(true);

        protected override bool Run()
        {
            Definition definition = InteractionDefinition as Definition;
            if (definition == null || Actor != Target || !MoonboundWatch.HumanForm(Actor)) return false;
            bool pack = definition.Pack;
            if (pack && !InPack(Actor)) return false;
            Terrain.WerewolfHuntTerrain hunt = Terrain.WerewolfHuntTerrain.Singleton.CreateInstance(Terrain.Singleton, Actor, GetPriority(), false, true) as Terrain.WerewolfHuntTerrain;
            if (hunt == null) return false;
            hunt.HuntAlone = !pack;
            if (ArcanaEvents.On) ArcanaEvents.Write("enchant", "moonbound.hunt", ArcanaEvents.NewId(), "sim", ArcanaEvents.Who(Actor), "pack", pack);
            return Actor.InteractionQueue.AddNext(hunt);
        }

        internal static bool InPack(Sim sim)
        {
            bool isPack;
            return sim.IsInGroupOrPackSituation(out isPack) && isPack;
        }

        public sealed class Definition : ImmediateInteractionDefinition<Sim, Sim, MoonboundHunt>, IHasTraitIcon, IHasMenuPathIcon
        {
            internal readonly bool Pack;
            public Definition() { }
            public Definition(bool pack) { Pack = pack; }

            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair)
            {
                return Localization.LocalizeString(Pack ? "Gameplay/Abstracts/ScriptObject/WerewolfHuntWithPack:Path" : "Gameplay/Abstracts/ScriptObject/WerewolfHunt:Path");
            }
            public ResourceKey GetTraitIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }
            public ResourceKey GetPathIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }
            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                if (autonomous || actor != target || !MoonboundWatch.HumanForm(actor) || actor.BuffManager.HasElement(BuffNames.Fatigued)) return false;
                return !Pack || InPack(actor);
            }
        }
    }

    // Remove only the native sunscreen granted by older Arcana builds.
    internal static class DaywalkerSun
    {
        internal static void Pulse()
        {
            Dictionary<ulong, bool> owned = EnchantmentNative.DaywalkerOwned;
            if (owned.Count == 0) return;
            foreach (ulong id in new List<ulong>(owned.Keys))
            {
                Sim sim = EnchantmentNative.SimFor(id);
                if (sim != null && sim.InWorld && sim.BuffManager != null) EnchantmentEffects.ReconcileDaywalker(sim);
            }
        }

        internal static void RemoveLegacy(Sim sim)
        {
            Dictionary<ulong, bool> owned = EnchantmentNative.DaywalkerOwned;
            ulong id = sim.SimDescription.SimDescriptionId;
            if (!owned.ContainsKey(id)) return;
            BuffInstance sparkly = sim.BuffManager.GetElement(BuffNames.Sparkly);
            if (sparkly != null && sparkly.BuffOrigin == Origin.FromFairy)
                sim.BuffManager.RemoveElement(BuffNames.Sparkly);
            owned.Remove(id);
        }
    }

    // One roll per exposure. Sickness is stopped during incubation where possible; allergies and
    // any sickness that skipped incubation are lifted at onset. Native cooldown dates are kept.
    internal static class HealthWard
    {
        // Exposure markers are past timestamps, so timer pruning leaves this prefix alone.
        internal const string Prefix = "enchant.health.";
        internal const string PassedKey = "enchant.health.passed";
        internal const string GermyKey = "enchant.health.germy";
        internal const string AllergyKey = "enchant.health.allergy";

        private static readonly FieldInfo Incubation = typeof(HealthManager).GetField("mSickIncubationAlarm", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo SickDate = typeof(HealthManager).GetField("mSickDate", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo AllergyDate = typeof(HealthManager).GetField("mAllergyDate", BindingFlags.Instance | BindingFlags.NonPublic);

        internal static bool Carrier(Sim sim)
        {
            return sim != null && sim.SimDescription != null && sim.SimDescription.HealthManager != null && EnchantmentRuntime.HasContext
                && EnchantmentRuntime.Carried(sim, EnchantmentTuning.Health) != null;
        }

        internal static void Pulse(Dictionary<ulong, Sim> carriers)
        {
            if (Incubation == null || SickDate == null) return;
            foreach (Sim sim in carriers.Values)
            {
                if (!Carrier(sim)) continue;
                HealthManager health = sim.SimDescription.HealthManager;
                SpellKnowledgeSkill state = SpellKnowledge.Read(sim.SimDescription, true);
                if (state == null) continue;
                AlarmHandle alarm = (AlarmHandle)Incubation.GetValue(health);
                if (alarm == AlarmHandle.kInvalidHandle)
                {
                    if (state.Timer(PassedKey) != 0L && !sim.BuffManager.HasElement(BuffNames.Germy)) state.SetTimer(PassedKey, 0L);
                    continue;
                }
                if (state.Timer(PassedKey) != 0L) continue;
                long correlation = ArcanaEvents.On ? ArcanaEvents.NewId() : 0L;
                if (RandomUtil.RandomChance(EnchantmentTuning.HealthResistance))
                {
                    sim.RemoveAlarm(alarm);
                    Incubation.SetValue(health, AlarmHandle.kInvalidHandle);
                    SickDate.SetValue(health, SimClock.CurrentTime());
                    if (ArcanaEvents.On) ArcanaEvents.Write("enchant", "health.sickness.prevented", correlation, "sim", ArcanaEvents.Who(sim));
                }
                else
                {
                    state.SetTimer(PassedKey, SimClock.CurrentTicks);
                    if (ArcanaEvents.On) ArcanaEvents.Write("enchant", "health.sickness.incubating", correlation, "sim", ArcanaEvents.Who(sim));
                }
            }
        }

        internal static void OnBuff(Sim sim, Event args)
        {
            if (!Carrier(sim)) return;
            BuffNames gained = BuffNames.Undefined;
            HasGuidEvent<BuffNames> guid = args as HasGuidEvent<BuffNames>;
            if (guid != null) gained = guid.Guid;
            if (gained == BuffNames.Germy) Onset(sim, BuffNames.Germy, GermyKey, SickDate);
            else if (gained == BuffNames.AllergyHaze) Onset(sim, BuffNames.AllergyHaze, AllergyKey, AllergyDate);
        }

        private static void Onset(Sim sim, BuffNames condition, string key, FieldInfo dateField)
        {
            SpellKnowledgeSkill state = SpellKnowledge.Read(sim.SimDescription, true);
            if (state == null) return;
            if (condition == BuffNames.Germy && state.Timer(PassedKey) != 0L)
            {
                // The incubation already had its roll; this is the same exposure.
                state.SetTimer(PassedKey, 0L);
                return;
            }
            long exposure = SimClock.CurrentTicks;
            if (dateField != null)
            {
                DateAndTime date = (DateAndTime)dateField.GetValue(sim.SimDescription.HealthManager);
                if (date.Ticks != 0) exposure = date.Ticks;
            }
            if (state.Timer(key) == exposure) return;
            state.SetTimer(key, exposure);
            bool resisted = RandomUtil.RandomChance(EnchantmentTuning.HealthResistance);
            if (ArcanaEvents.On) ArcanaEvents.Write("enchant", resisted ? "health.onset.resisted" : "health.onset.taken", ArcanaEvents.NewId(), "sim", ArcanaEvents.Who(sim), "buff", condition);
            if (!resisted) return;
            BuffInstance instance = sim.BuffManager.GetElement(condition);
            JournalBootstrap.RunLater(delegate
            {
                if (sim.HasBeenDestroyed || sim.BuffManager == null || !Carrier(sim)) return;
                if (object.ReferenceEquals(sim.BuffManager.GetElement(condition), instance)) sim.BuffManager.RemoveElement(condition);
            });
        }

        internal static void Clear() { }
    }
}
