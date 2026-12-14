namespace Arcana
{
    using global::System;
    using global::System.Collections.Generic;
    using global::System.Reflection;
    using global::System.Text;
    using global::Sims3.Gameplay;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.Controllers;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Interfaces;
    using global::Sims3.Gameplay.Objects;
    using global::Sims3.Gameplay.Objects.Gardening;
    using global::Sims3.Gameplay.Scuba;
    using global::Sims3.Gameplay.Services;
    using global::Sims3.Gameplay.Socializing;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;
    using global::Sims3.UI;
    using global::Sims3.UI.Hud;

    internal enum DeathProtection
    {
        None,
        SecondChance,
        CheatDeath
    }

    internal static class DeathProtectionRules
    {
        // EA's own outcomes always win, in EA's order; Arcana never charges a protection for them.
        internal static string NativeOutcome(bool alive, bool oldAge, bool diving, bool unlucky, bool ranting, bool flower)
        {
            if (alive) return "alive";
            if (oldAge) return "old_age";
            if (diving) return "diving";
            if (unlucky) return "native_unlucky";
            if (ranting) return "native_ranting";
            if (flower) return "native_flower";
            return null;
        }

        // Second Chance is certain and spares the wish; the wish rolls only when no charm applies.
        internal static DeathProtection Choose(bool charm, bool wish, float roll, float chance)
        {
            if (charm) return DeathProtection.SecondChance;
            return wish && roll >= 0f && roll < chance ? DeathProtection.CheatDeath : DeathProtection.None;
        }
    }

    internal static class DeathManagement
    {
        [Persistable(false)] private static readonly Dictionary<ulong, bool> requests = new Dictionary<ulong, bool>();

        internal static bool CanRequest(Sim sim)
        {
            if (!JournalBootstrap.IsWorldReady || sim == null || sim.HasBeenDestroyed || sim.SimDescription == null || sim.InteractionQueue == null) return false;
            SimDescription desc = sim.SimDescription;
            if (!desc.IsValidDescription || !desc.IsHuman || !desc.YoungAdultOrAbove || desc.IsDead || desc.IsGhost ||
                desc.DeathStyle != SimDescription.DeathType.None || sim.DeathReactionBroadcast != null || !sim.CanBeKilled()) return false;
            InteractionInstance current = sim.CurrentInteraction;
            return !requests.ContainsKey(desc.SimDescriptionId) && !(current is Urnstone.KillSim) &&
                !(current != null && current.InteractionDefinition is SocialInteractionB.DefinitionDeathInteraction) &&
                !sim.InteractionQueue.HasInteractionOfType(Urnstone.KillSim.Singleton);
        }

        // Acceptance is not a completed death. EA owns rescue, reaping, graves and household changes.
        internal static bool TryRequest(Sim sim, SimDescription.DeathType cause)
        {
            if (cause == SimDescription.DeathType.None || !CanRequest(sim)) return false;
            ulong id = sim.SimDescription.SimDescriptionId;
            requests.Add(id, true);
            try { return sim.Kill(cause); }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.Report("Requesting native death", error); return false; }
            finally { requests.Remove(id); }
        }

        internal const string Category = "death";
        internal const string SaveBlockedKey = "Arcana.Death.SaveBlocked";
        private const ulong UnluckyKey = (ulong)TraitNames.Unlucky;

        private static ReapingSeams seams;
        private static ReapingDefinition proxy;
        private static string integration = "not_installed";
        private static bool displaced;

        private static readonly Dictionary<ulong, ReapingAttempt> attempts = new Dictionary<ulong, ReapingAttempt>();
        private static readonly List<ReapingAttempt> armed = new List<ReapingAttempt>();
        [PersistableStatic] private static List<ulong> sTemporaryTraits;

        internal static bool ProtectionAvailable
        {
            get { return proxy != null && !displaced && JournalBootstrap.IsWorldReady; }
        }

        internal static ReapingSeams Seams { get { return seams; } }

        private static List<ulong> Markers
        {
            get { if (sTemporaryTraits == null) sTemporaryTraits = WorldStateOwnership.Own("deathTemporaryTraits", new List<ulong>()); return sTemporaryTraits; }
        }

        // Runs from the startup instantiator, before any reaping method is compiled, and only over EA's own definition.
        internal static void Install()
        {
            if (proxy != null || seams != null) return;
            try
            {
                ReapingSeams resolved = ReapingSeams.Resolve();
                if (resolved == null) { integration = "unavailable:native_members"; return; }
                object current = resolved.Singleton.GetValue(null);
                if (current == null || current.GetType() != resolved.NativeDefinition)
                {
                    integration = "foreign:" + (current == null ? "null" : current.GetType().FullName);
                    return;
                }
                ReapingDefinition installed = new ReapingDefinition((InteractionDefinition)current);
                resolved.Singleton.SetValue(null, installed);
                if (!object.ReferenceEquals(resolved.Singleton.GetValue(null), installed))
                {
                    integration = "unavailable:write_rejected";
                    return;
                }
                seams = resolved;
                proxy = installed;
                integration = "installed";
            }
            catch (Exception error)
            {
                integration = "unavailable:" + error.GetType().Name;
                JournalBootstrap.Report("Installing the reaping integration", error);
            }
        }

        internal static void ReconcileWorld(bool transitioning)
        {
            WorldStateOwnership.Reconcile("deathTemporaryTraits", ref sTemporaryTraits, transitioning);
            if (sTemporaryTraits == null || sTemporaryTraits.Count == 0) return;
            foreach (ulong id in new List<ulong>(sTemporaryTraits))
                JournalBootstrap.TryRun("Repairing a saved reaping state", delegate { RepairLoaded(id); });
            sTemporaryTraits.Clear();
        }

        // A save cannot normally hold the temporary entry, so a marker found on load means it was written mid-rescue.
        private static void RepairLoaded(ulong id)
        {
            SimDescription desc = SimDescription.Find(id);
            TraitManager traits = desc == null ? null : desc.TraitManager;
            bool removed = traits != null && traits.HasElement(TraitNames.Unlucky);
            if (removed) traits.RemoveElement(TraitNames.Unlucky);
            ArcanaEvents.Write(Category, "repair.loaded", 0L, "victim", id.ToString("x"), "removed", removed);
        }

        internal static void Start()
        {
            attempts.Clear();
            if (proxy == null)
            {
                ArcanaEvents.Write(Category, "integration", 0L, "state", integration);
                return;
            }
            object current = null;
            try { current = seams.Singleton.GetValue(null); }
            catch (Exception) { }
            displaced = !object.ReferenceEquals(current, proxy);
            ArcanaEvents.Write(Category, "integration", 0L, "state", displaced ? "displaced" : integration,
                "owner", current == null ? "null" : current.GetType().FullName);
        }

        internal static void Stop()
        {
            foreach (ReapingAttempt attempt in new List<ReapingAttempt>(armed))
            {
                try { Disarm(attempt, "world_exit"); }
                catch (ResetException) { throw; }
                catch (Exception error) { JournalBootstrap.ReportOnce("Releasing reaping state", error); }
            }
            armed.Clear();
            attempts.Clear();
        }

        internal static void ClearSaved() { sTemporaryTraits = null; }

        // Ordinary deaths receive EA's own interaction with EA's pair, callbacks and tuning.
        internal static InteractionInstance Create(ReapingDefinition definition, ref InteractionInstanceParameters parameters)
        {
            InteractionDefinition native = definition.Native;
            InteractionObjectPair original = parameters.InteractionObjectPair;
            Sim grim = parameters.Actor as Sim;
            Sim victim = parameters.Target as Sim;
            long correlation = ArcanaEvents.On ? ArcanaEvents.NewId() : 0L;
            InteractionObjectPair pair = NativePair(definition, original, true);
            if (pair == null)
            {
                Trace("reap.pair_unsupported", correlation, victim, grim, original == null ? "null" : original.GetType().FullName, null);
                return native.CreateInstanceFromParameters(ref parameters);
            }
            if (correlation != 0L && object.ReferenceEquals(pair.InteractionDefinition, native)) pair = ReapingProbe.Wrap(pair, correlation, victim, native);
            if (!object.ReferenceEquals(pair, original)) parameters.SetInteractionObjectPair(pair);

            ReapingAttempt attempt = null;
            try { attempt = Decide(grim, victim, correlation); }
            catch (ResetException) { throw; }
            catch (Exception error)
            {
                attempt = null;
                JournalBootstrap.Report("Choosing a reaping outcome", error);
                Trace("reap.error", correlation, victim, grim, error.GetType().Name, error.Message);
            }
            if (attempt == null) return native.CreateInstanceFromParameters(ref parameters);

            MagicalReapSoul reap = new MagicalReapSoul();
            reap.Init(ref parameters);
            reap.Bind(attempt);
            reap.ConfigureInteraction();
            return reap;
        }

        internal static InteractionObjectPair NativePair(ReapingDefinition definition, InteractionObjectPair pair, bool keepCallbacks)
        {
            if (pair == null || !object.ReferenceEquals(pair.InteractionDefinition, definition)) return pair;
            InteractionDefinition native = definition.Native;
            Type type = pair.GetType();
            if (type == typeof(InteractionObjectPair) || !keepCallbacks) return new InteractionObjectPair(native, pair.Target);
            if (type != typeof(IopWithCallbacks) || seams == null) return null;
            return new IopWithCallbacks(native, pair.Target, (Callback)seams.Start.GetValue(pair),
                (Callback)seams.Completion.GetValue(pair), (Callback)seams.Failure.GetValue(pair));
        }

        private static ReapingAttempt Decide(Sim grim, Sim victim, long correlation)
        {
            GrimReaperSituation situation = grim == null ? null : ServiceSituation.FindServiceSituationInvolving(grim) as GrimReaperSituation;
            string reason = Ineligible(grim, victim, situation);
            if (reason != null)
            {
                Trace("reap.native", correlation, victim, grim, reason, situation);
                return null;
            }
            SimDescription desc = victim.SimDescription;
            ulong id = desc.SimDescriptionId;
            ulong death = DeathId(victim);
            ReapingAttempt previous;
            if (death != 0UL && attempts.TryGetValue(id, out previous) && previous.DeathId == death)
            {
                Trace("reap.native", correlation, victim, grim, "attempt_used:" + previous.Source, situation);
                return null;
            }

            ReapingAttempt attempt = new ReapingAttempt(correlation, grim, victim, death, desc.DeathStyle);
            EnchantmentRecord charm = EnchantmentRuntime.CarriedNow(victim, EnchantmentTuning.SecondChance);
            WishRecord wish = WishState.Read(desc, false);
            bool granted = wish != null && wish.DeathProtection;
            if (charm == null && granted)
            {
                attempt.Chance = WishRules.DeathChance(wish.DeathEscapes);
                attempt.Roll = RandomUtil.GetFloat(100f);
            }
            attempt.Source = DeathProtectionRules.Choose(charm != null, granted, attempt.Roll, attempt.Chance);
            if (attempt.Source == DeathProtection.SecondChance) attempt.RecordId = charm.Id;
            attempts[id] = attempt;
            if (ArcanaEvents.On)
                ArcanaEvents.Write(Category, "reap.decided", correlation, "victim", ArcanaEvents.Who(victim), "source", attempt.Source,
                    "charm", charm == null ? "none" : charm.Id.ToString("x"), "wish", wish != null && wish.DeathProtection,
                    "roll", attempt.Roll, "chance", attempt.Chance, "death", attempt.Style, "killsim", death.ToString("x"),
                    "situation", Identity(situation), "definition", "arcana");
            return attempt.Source == DeathProtection.None ? null : attempt;
        }

        // Native rescues keep EA's order: genuine Unlucky, Ranting and Death Flowers are never preempted.
        private static string Ineligible(Sim grim, Sim victim, GrimReaperSituation situation)
        {
            if (!ProtectionAvailable) return "integration:" + (displaced ? "displaced" : integration);
            if (grim == null || victim == null || victim.HasBeenDestroyed || situation == null) return "context";
            SimDescription desc = victim.SimDescription;
            if (desc == null || !victim.IsHuman) return "species";
            TraitManager traits = victim.TraitManager;
            if (traits == null) return "traits";
            SimDescription.DeathType style = desc.DeathStyle;
            return DeathProtectionRules.NativeOutcome(style == SimDescription.DeathType.None, style == SimDescription.DeathType.OldAge,
                victim.Posture is ScubaDiving && !desc.IsMermaid, traits.HasElement(TraitNames.Unlucky),
                style == SimDescription.DeathType.Ranting && !traits.HasElement(TraitNames.ThereAndBackAgain),
                victim.Inventory != null && victim.Inventory.Find<DeathFlower>() != null);
        }

        private static ulong DeathId(Sim victim)
        {
            Urnstone.KillSim kill = victim.CurrentInteraction as Urnstone.KillSim;
            return kill == null ? 0UL : kill.Id;
        }

        internal static void Arm(ReapingAttempt attempt)
        {
            if (attempt.Armed || attempt.Finished) return;
            try
            {
                string reason = ArmBlocker(attempt);
                if (reason != null)
                {
                    attempt.Blocked = reason;
                    Trace("reap.arm_skipped", attempt.Correlation, attempt.Victim, attempt.Grim, reason, attempt.Instance.Situation);
                    return;
                }
                MagicalReapSoul reap = attempt.Instance;
                attempt.Machine = reap.DeathMachine;
                attempt.NativeUnlucky = seams.UnluckyHandler(reap);
                attempt.Machine.EventFired += attempt.OnEvent;
                attempt.Subscribed = true;
                Sims3.Gameplay.Gameflow.Singleton.DisableSave(reap, SaveBlockedKey);
                attempt.SaveLocked = true;
                attempt.Temporary = TemporaryUnlucky.Install(attempt.Victim);
                if (attempt.Temporary == null)
                {
                    Disarm(attempt, "trait_unavailable");
                    Trace("reap.arm_skipped", attempt.Correlation, attempt.Victim, attempt.Grim, "trait_unavailable", reap.Situation);
                    return;
                }
                attempt.Armed = true;
                armed.Add(attempt);
                Simulator.AddObject(new Sims3.UI.OneShotFunctionTask(attempt.Watch));
                if (ArcanaEvents.On)
                    ArcanaEvents.Write(Category, "reap.armed", attempt.Correlation, "victim", ArcanaEvents.Who(attempt.Victim),
                        "source", attempt.Source, "progress", reap.Progress, "handler", attempt.NativeUnlucky != null,
                        "temporary", "installed", "save", "locked");
            }
            catch (ResetException)
            {
                Disarm(attempt, "reset");
                throw;
            }
            catch (Exception error)
            {
                Disarm(attempt, "error");
                JournalBootstrap.Report("Preparing a magical rescue", error);
                Trace("reap.error", attempt.Correlation, attempt.Victim, attempt.Grim, error.GetType().Name, error.Message);
            }
        }

        private static string ArmBlocker(ReapingAttempt attempt)
        {
            MagicalReapSoul reap = attempt.Instance;
            Sim victim = attempt.Victim;
            if (!ProtectionAvailable) return "integration";
            if (!reap.AtBranchPoint) return "progress:" + reap.Progress;
            if (reap.Target != victim || victim.HasBeenDestroyed || victim.SimDescription != attempt.Description) return "victim";
            if (reap.DeathMachine == null || reap.Situation == null) return "situation";
            string native = Ineligible(attempt.Grim, victim, reap.Situation);
            if (native != null) return native;
            if (attempt.Source == DeathProtection.SecondChance)
            {
                EnchantmentRecord charm = EnchantmentRuntime.CarriedNow(victim, EnchantmentTuning.SecondChance);
                if (charm == null || charm.Id != attempt.RecordId) return "charm_lost";
            }
            else
            {
                WishRecord wish = WishState.Read(attempt.Description, false);
                if (wish == null || !wish.DeathProtection) return "wish_lost";
            }
            return null;
        }

        // The entry goes first; the save lock is lifted only once nothing temporary remains.
        internal static void ReleaseTemporary(ReapingAttempt attempt, string why)
        {
            TemporaryUnlucky temporary = attempt.Temporary;
            try
            {
                if (temporary != null && !temporary.Released)
                {
                    temporary.Release();
                    if (ArcanaEvents.On)
                        ArcanaEvents.Write(Category, "reap.temporary_removed", attempt.Correlation, "victim", ArcanaEvents.Who(attempt.Victim),
                            "why", why, "outcome", temporary.Outcome, "progress", attempt.Instance.Progress);
                }
            }
            finally
            {
                if (attempt.SaveLocked)
                {
                    attempt.SaveLocked = false;
                    Sims3.Gameplay.Gameflow.Singleton.EnableSave(attempt.Instance);
                }
            }
        }

        private static void Disarm(ReapingAttempt attempt, string why)
        {
            try { ReleaseTemporary(attempt, why); }
            finally
            {
                if (attempt.Subscribed)
                {
                    attempt.Subscribed = false;
                    if (attempt.Machine != null) attempt.Machine.EventFired -= attempt.OnEvent;
                }
                armed.Remove(attempt);
            }
        }

        // Mirrors EA's private Unlucky callback without its trait notification.
        internal static void Restore(ReapingAttempt attempt)
        {
            MagicalReapSoul reap = attempt.Instance;
            reap.MarkRestored();
            ReleaseTemporary(attempt, "restore");
            if (ArcanaEvents.On)
                ArcanaEvents.Write(Category, "reap.restore", attempt.Correlation, "victim", ArcanaEvents.Who(attempt.Victim),
                    "grave", ObjectId(reap.Grave), "graves", GraveList(attempt.Description));
            seams.Resurrect(reap);
            attempt.Restored = true;
            Feedback(attempt);
        }

        internal static void AfterRun(ReapingAttempt attempt, bool result)
        {
            try
            {
                Disarm(attempt, "run_end");
                RemoveStaleHandler(attempt);
                Commit(attempt, "run");
                if (ArcanaEvents.On)
                    ArcanaEvents.Write(Category, "reap.run_end", attempt.Correlation, "victim", ArcanaEvents.Who(attempt.Victim),
                        "result", result, "progress", attempt.Instance.Progress, "alive", Rescued(attempt), "committed", attempt.Committed,
                        "graves", GraveList(attempt.Description));
            }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.Report("Finishing a magical rescue", error); }
        }

        internal static void AfterCleanup(ReapingAttempt attempt)
        {
            try
            {
                Disarm(attempt, "cleanup");
                Commit(attempt, "cleanup");
                string departure = attempt.Committed ? RequestDeparture(attempt) : "not_rescued";
                if (ArcanaEvents.On)
                    ArcanaEvents.Write(Category, "reap.cleanup", attempt.Correlation, "victim", ArcanaEvents.Who(attempt.Victim),
                        "progress", attempt.Instance.Progress, "alive", Rescued(attempt), "committed", attempt.Committed,
                        "departure", departure, "graves", GraveList(attempt.Description), "situation", Identity(attempt.Instance.Situation));
            }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.Report("Finishing a magical rescue", error); }
            finally
            {
                attempt.Finished = true;
                ReapingAttempt stored;
                if (attempt.Description != null && attempts.TryGetValue(attempt.Description.SimDescriptionId, out stored) && stored == attempt)
                    attempts.Remove(attempt.Description.SimDescriptionId);
            }
        }

        // EA leaves an unfired one-shot Unlucky handler on Grim's shared state machine; this one belongs to a finished run.
        private static void RemoveStaleHandler(ReapingAttempt attempt)
        {
            StateMachineClient machine = attempt.Machine;
            if (attempt.Swapped || attempt.NativeUnlucky == null || machine == null || !machine.HasEventHandler(attempt.NativeUnlucky)) return;
            machine.RemoveEventHandler(attempt.NativeUnlucky);
            ArcanaEvents.Write(Category, "reap.stale_handler_removed", attempt.Correlation, "victim", ArcanaEvents.Who(attempt.Victim),
                "progress", attempt.Instance.Progress);
        }

        private static bool Rescued(ReapingAttempt attempt)
        {
            Sim victim = attempt.Victim;
            SimDescription desc = attempt.Description;
            return attempt.Armed && victim != null && !victim.HasBeenDestroyed && victim.SimDescription == desc && desc != null
                && desc.SimDescriptionId == attempt.VictimId && desc.DeathStyle == SimDescription.DeathType.None && !desc.IsGhost;
        }

        // A protection is charged only after EA has restored the same living Sim.
        private static void Commit(ReapingAttempt attempt, string stage)
        {
            if (attempt.Committed || !Rescued(attempt)) return;
            attempt.Committed = true;
            string detail;
            if (attempt.Source == DeathProtection.SecondChance)
            {
                int left;
                detail = EnchantmentRuntime.Spend(attempt.RecordId, out left) ? "uses_left:" + left : "record_missing";
            }
            else
            {
                WishRecord wish = WishState.Read(attempt.Description, true);
                if (wish != null) wish.DeathEscapes = Math.Max(0, wish.DeathEscapes) + 1;
                detail = wish == null ? "record_missing" : "escapes:" + wish.DeathEscapes;
            }
            if (!attempt.FeedbackShown) Feedback(attempt);
            if (ArcanaEvents.On)
                ArcanaEvents.Write(Category, "reap.committed", attempt.Correlation, "victim", ArcanaEvents.Who(attempt.Victim),
                    "source", attempt.Source, "stage", stage, "swapped", attempt.Swapped, "detail", detail);
        }

        // Grim may only be sent away once EA has chosen to socialize with no reaping, chess or pet save left.
        private static string RequestDeparture(ReapingAttempt attempt)
        {
            GrimReaperSituation situation = attempt.Instance.Situation;
            if (situation == null || situation.SituationExited) return "no_situation";
            Situation child = situation.Child;
            if (child == null || child.GetType() != typeof(GrimReaperSituation.Socializing)) return child == null ? "none" : "native:" + child.GetType().Name;
            if (situation.ChessOpponent != null || situation.PetSavior != null || situation.FindClosestDeadSim() != null) return "pending";
            situation.SetState(new GrimReaperSituation.Leave(situation));
            return "leave";
        }

        private static void Feedback(ReapingAttempt attempt)
        {
            if (attempt.FeedbackShown) return;
            attempt.FeedbackShown = true;
            Sim victim = attempt.Victim;
            if (victim == null || victim.HasBeenDestroyed || victim.SimDescription == null) return;
            JournalBootstrap.TryRun("Showing a magical rescue", delegate
            {
                if (!Notifies(victim)) return;
                string name = victim.SimDescription.FirstName;
                string text = attempt.Source == DeathProtection.SecondChance
                    ? JournalText.Format("Arcana.Death.Rescue.SecondChance", name) : JournalText.Format("Arcana.Death.Rescue.CheatDeath", name);
                Sim grim = attempt.Grim;
                ObjectGuid speaker = grim == null || grim.HasBeenDestroyed ? victim.ObjectId : grim.ObjectId;
                StyledNotification.Show(new StyledNotification.Format(text, speaker, victim.ObjectId,
                    StyledNotification.NotificationStyle.kGameMessagePositive));
            });
            JournalBootstrap.TryRun("Showing a magical rescue glow", delegate { Glow(victim); });
        }

        private static bool Notifies(Sim victim)
        {
            try { return GrimReaperSituation.ShouldDoDeathEvent(victim); }
            catch (ResetException) { throw; }
            catch (Exception) { return false; }
        }

        private static void Glow(Sim sim)
        {
            if (!Flash(sim, LookingLivelyReaction.Flash, Sim.FXJoints.Pelvis)) Flash(sim, LookingLivelyReaction.FallbackFlash, Sim.FXJoints.Spine0);
        }

        private static bool Flash(Sim sim, string name, Slot joint)
        {
            VisualEffect effect = VisualEffect.Create(name);
            if (effect == null) return false;
            bool handedOff = false;
            try
            {
                if (!effect.ParentTo(sim, joint) || !effect.Start(VisualEffect.TransitionType.SoftTransition, false)) return false;
                effect.SetAutoDestroy(true);
                handedOff = true;
                return true;
            }
            finally { if (!handedOff) effect.Dispose(); }
        }

        internal static void Trace(string name, long correlation, Sim victim, Sim grim, string reason, object context)
        {
            if (correlation == 0L || !ArcanaEvents.On) return;
            GrimReaperSituation situation = context as GrimReaperSituation;
            ArcanaEvents.Write(Category, name, correlation, "victim", ArcanaEvents.Who(victim), "grim", ArcanaEvents.Who(grim),
                "reason", reason, "detail", situation == null ? (context == null ? "-" : context.ToString()) : "",
                "situation", Identity(situation), "state", situation == null || situation.Child == null ? "-" : situation.Child.GetType().Name,
                "definition", seams == null ? "native" : "arcana:" + (displaced ? "displaced" : integration));
        }

        internal static string Identity(Situation situation)
        {
            return situation == null ? "none" : situation.GetHashCode().ToString("x");
        }

        internal static string ObjectId(Urnstone grave)
        {
            return grave == null ? "none" : grave.ObjectId.Value.ToString("x");
        }

        // Diagnostic only: lists every grave that belongs to the victim, so duplicates show at once.
        internal static string GraveList(SimDescription desc)
        {
            if (desc == null || !ArcanaEvents.On) return "-";
            StringBuilder text = new StringBuilder();
            foreach (Urnstone grave in Sims3.Gameplay.Queries.GetObjects<Urnstone>())
            {
                if (grave == null || grave.HasBeenDestroyed || grave.DeadSimsDescription != desc) continue;
                if (text.Length > 0) text.Append(',');
                text.Append(grave.ObjectId.Value.ToString("x"));
            }
            return text.Length == 0 ? "none" : text.ToString();
        }

        internal static void Mark(ulong id)
        {
            List<ulong> markers = Markers;
            if (!markers.Contains(id)) markers.Add(id);
        }

        internal static void Unmark(ulong id)
        {
            if (sTemporaryTraits != null) sTemporaryTraits.Remove(id);
        }

        internal static Dictionary<ulong, Trait> TraitValues(TraitManager traits)
        {
            return traits == null || seams == null ? null : seams.TraitValues.GetValue(traits) as Dictionary<ulong, Trait>;
        }

        internal static ulong Unlucky { get { return UnluckyKey; } }
    }

    // Every private or initonly native member is resolved and type-checked once; a mismatch disables the feature.
    internal sealed class ReapingSeams
    {
        internal FieldInfo Singleton;
        internal Type NativeDefinition;
        internal FieldInfo Start, Completion, Failure;
        internal FieldInfo TraitValues;
        private MethodInfo resurrect;
        private MethodInfo unlucky;

        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        internal static ReapingSeams Resolve()
        {
            ReapingSeams result = new ReapingSeams();
            Type reap = typeof(GrimReaperSituation.ReapSoul);
            result.Singleton = reap.GetField("Singleton", BindingFlags.Static | BindingFlags.Public);
            result.NativeDefinition = reap.GetNestedType("Definition", BindingFlags.NonPublic);
            result.Start = typeof(IopWithCallbacks).GetField("mCallbackOnStart", Private);
            result.Completion = typeof(IopWithCallbacks).GetField("mCallbackOnCompletion", Private);
            result.Failure = typeof(IopWithCallbacks).GetField("mCallbackOnFailure", Private);
            result.TraitValues = typeof(GenericManager<TraitNames, Trait, Trait>).GetField("mValues", Private);
            result.resurrect = reap.GetMethod("EventCallbackResurrectSim", Private, null, Type.EmptyTypes, null);
            result.unlucky = reap.GetMethod("EventCallbackResurrectSimUnlucky", Private, null,
                new Type[] { typeof(StateMachineClient), typeof(IEvent) }, null);
            if (result.Singleton == null || result.Singleton.FieldType != typeof(InteractionDefinition) || result.NativeDefinition == null
                || !typeof(InteractionDefinition).IsAssignableFrom(result.NativeDefinition)) return null;
            if (!IsCallback(result.Start) || !IsCallback(result.Completion) || !IsCallback(result.Failure)) return null;
            if (result.TraitValues == null || result.TraitValues.FieldType != typeof(Dictionary<ulong, Trait>)) return null;
            if (result.resurrect == null || result.resurrect.ReturnType != typeof(void)) return null;
            if (result.unlucky == null || result.unlucky.ReturnType != typeof(void)) return null;
            return result;
        }

        private static bool IsCallback(FieldInfo field) { return field != null && field.FieldType == typeof(Callback); }

        internal void Resurrect(GrimReaperSituation.ReapSoul reap)
        {
            try { resurrect.Invoke(reap, null); }
            catch (TargetInvocationException error)
            {
                if (error.InnerException != null) throw error.InnerException;
                throw;
            }
        }

        // Equal to EA's registered handler, so the shared state machine can drop exactly that one callback.
        internal SacsEventHandler UnluckyHandler(GrimReaperSituation.ReapSoul reap)
        {
            try { return Delegate.CreateDelegate(typeof(SacsEventHandler), reap, unlucky) as SacsEventHandler; }
            catch (ResetException) { throw; }
            catch (Exception) { return null; }
        }
    }

    // Forwards everything to EA's definition; only the situation factory can choose the magical outcome.
    [DoesntRequireTuning]
    internal sealed class ReapingDefinition : InteractionDefinition, IUsableDuringFire
    {
        private readonly InteractionDefinition native;

        internal ReapingDefinition(InteractionDefinition original) { native = original; }

        internal InteractionDefinition Native { get { return native; } }

        public string GetInteractionName(IActor actor, IGameObject target, InteractionObjectPair interaction)
        {
            return native.GetInteractionName(actor, target, DeathManagement.NativePair(this, interaction, false));
        }

        public string GetInteractionName(ref InteractionInstanceParameters parameters)
        {
            InteractionInstanceParameters copy = parameters;
            copy.SetInteractionObjectPair(DeathManagement.NativePair(this, copy.InteractionObjectPair, false));
            return native.GetInteractionName(ref copy);
        }

        public InteractionTestResult Test(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
        {
            InteractionInstanceParameters copy = parameters;
            copy.SetInteractionObjectPair(DeathManagement.NativePair(this, copy.InteractionObjectPair, false));
            return native.Test(ref copy, ref greyedOutTooltipCallback);
        }

        public InteractionInstance CreateInstance(IGameObject target, IActor actor, InteractionPriority priority, bool isAutonomous, bool cancellableByPlayer)
        {
            return native.CreateInstance(target, actor, priority, isAutonomous, cancellableByPlayer);
        }

        public InteractionInstance CreateInstanceWithCallbacks(IGameObject target, IActor actor, InteractionPriority priority, bool isAutonomous,
            bool cancellableByPlayer, Callback onStarted, Callback onCompleted, Callback onFailed)
        {
            return native.CreateInstanceWithCallbacks(target, actor, priority, isAutonomous, cancellableByPlayer, onStarted, onCompleted, onFailed);
        }

        public InteractionInstance CreateInstanceFromParameters(ref InteractionInstanceParameters parameters)
        {
            return DeathManagement.Create(this, ref parameters);
        }

        public string[] GetPath(bool isFemale) { return native.GetPath(isFemale); }

        public void AddInteractions(InteractionObjectPair iop, IActor actor, List<InteractionObjectPair> results)
        {
            native.AddInteractions(iop, actor, results);
        }

        public void PopulatePieMenuPicker(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> listObjs,
            out List<ObjectPicker.HeaderInfo> headers, out int NumSelectableRows)
        {
            native.PopulatePieMenuPicker(ref parameters, out listObjs, out headers, out NumSelectableRows);
        }

        public MenuItem.ObjectPickerTitleDelegate GetPickerTitleDelegate() { return native.GetPickerTitleDelegate(); }
    }

    // EA's complete ReapSoul runs unchanged; the subclass only supplies the Unlucky predicate at the branch.
    public sealed class MagicalReapSoul : GrimReaperSituation.ReapSoul
    {
        [Persistable(false)] private ReapingAttempt attempt;

        internal void Bind(ReapingAttempt value)
        {
            attempt = value;
            value.Instance = this;
        }

        internal bool AtBranchPoint { get { return mDeathProgress == DeathProgress.GravePlaced; } }
        internal bool PastBranchPoint { get { return mDeathProgress > DeathProgress.GravePlaced; } }
        internal bool AwaitingRestore { get { return mDeathProgress == DeathProgress.UnluckyStarted; } }
        internal string Progress { get { return mDeathProgress.ToString(); } }
        internal StateMachineClient DeathMachine { get { return mSMCDeath; } }
        internal GrimReaperSituation Situation { get { return mSituation; } }
        internal Urnstone Grave { get { return mGrave; } }

        internal void MarkRestored() { mDeathProgress = DeathProgress.UnluckyPostEvent; }

        protected override bool Run()
        {
            ReapingAttempt current = attempt;
            bool result = false;
            try
            {
                result = base.Run();
                return result;
            }
            finally
            {
                if (current != null) DeathManagement.AfterRun(current, result);
            }
        }

        protected override bool OnBeginSocialInteractionDone()
        {
            bool result = base.OnBeginSocialInteractionDone();
            if (attempt != null) DeathManagement.Arm(attempt);
            return result;
        }

        public override void Cleanup()
        {
            ReapingAttempt current = attempt;
            try { base.Cleanup(); }
            finally
            {
                if (current != null) DeathManagement.AfterCleanup(current);
            }
        }
    }

    internal sealed class ReapingAttempt
    {
        internal readonly long Correlation;
        internal readonly Sim Grim;
        internal readonly Sim Victim;
        internal readonly SimDescription Description;
        internal readonly ulong VictimId;
        internal readonly ulong DeathId;
        internal readonly SimDescription.DeathType Style;
        internal DeathProtection Source;
        internal ulong RecordId;
        internal float Roll = -1f;
        internal float Chance = -1f;
        internal MagicalReapSoul Instance;
        internal StateMachineClient Machine;
        internal SacsEventHandler NativeUnlucky;
        internal TemporaryUnlucky Temporary;
        internal string Blocked;
        internal bool Armed, Subscribed, SaveLocked, Swapped, Restored, Committed, FeedbackShown, Finished;
        private int watches;

        private const int WatchLimit = 240;

        internal ReapingAttempt(long correlation, Sim grim, Sim victim, ulong death, SimDescription.DeathType style)
        {
            Correlation = correlation;
            Grim = grim;
            Victim = victim;
            Description = victim.SimDescription;
            VictimId = Description.SimDescriptionId;
            DeathId = death;
            Style = style;
        }

        // Removes the temporary entry at the first yield after EA has read it.
        internal void Watch()
        {
            if (Finished || Temporary == null || Temporary.Released) return;
            if (Instance.PastBranchPoint || ++watches > WatchLimit)
            {
                JournalBootstrap.TryRun("Releasing a magical rescue", delegate
                {
                    DeathManagement.ReleaseTemporary(this, Instance.PastBranchPoint ? "branch_read" : "watch_limit");
                });
                return;
            }
            Simulator.AddObject(new Sims3.UI.OneShotFunctionTask(Watch));
        }

        internal void OnEvent(StateMachineClient sender, IEvent evt)
        {
            if (evt == null || Finished || !object.ReferenceEquals(sender, Machine)) return;
            if (Instance.PastBranchPoint && Temporary != null && !Temporary.Released) DeathManagement.ReleaseTemporary(this, "event");
            if (evt.EventId != 101u || Swapped || !Instance.AwaitingRestore || NativeUnlucky == null) return;
            if (!sender.HasEventHandler(NativeUnlucky)) return;
            sender.RemoveEventHandler(NativeUnlucky);
            Swapped = true;
            try { DeathManagement.Restore(this); }
            catch (ResetException) { throw; }
            catch (Exception error)
            {
                DeathManagement.Trace("reap.error", Correlation, Victim, Grim, error.GetType().Name, error.Message);
                throw;
            }
        }
    }

    // A side-effect-free dictionary entry, owned by reference; a genuine Unlucky trait is never touched.
    internal sealed class TemporaryUnlucky
    {
        private readonly SimDescription description;
        private readonly ulong id;
        private readonly TraitManager manager;
        private readonly Dictionary<ulong, Trait> values;
        private readonly Trait entry;
        internal bool Released;
        internal string Outcome = "installed";

        private TemporaryUnlucky(SimDescription desc, TraitManager traits, Dictionary<ulong, Trait> dictionary, Trait trait)
        {
            description = desc;
            id = desc.SimDescriptionId;
            manager = traits;
            values = dictionary;
            entry = trait;
        }

        internal static TemporaryUnlucky Install(Sim victim)
        {
            SimDescription desc = victim.SimDescription;
            TraitManager traits = victim.TraitManager;
            Dictionary<ulong, Trait> dictionary = DeathManagement.TraitValues(traits);
            if (desc == null || dictionary == null || dictionary.ContainsKey(DeathManagement.Unlucky)) return null;
            Trait trait = TraitManager.GetTraitFromDictionary(TraitNames.Unlucky);
            if (trait == null) return null;
            DeathManagement.Mark(desc.SimDescriptionId);
            try { dictionary.Add(DeathManagement.Unlucky, trait); }
            catch
            {
                DeathManagement.Unmark(desc.SimDescriptionId);
                throw;
            }
            return new TemporaryUnlucky(desc, traits, dictionary, trait);
        }

        internal void Release()
        {
            if (Released) return;
            Released = true;
            try
            {
                Trait current;
                if (values.TryGetValue(DeathManagement.Unlucky, out current) && object.ReferenceEquals(current, entry))
                {
                    values.Remove(DeathManagement.Unlucky);
                    Outcome = "removed";
                }
                else Outcome = current == null ? "absent" : "kept_foreign";
                // EA's trait API refuses a duplicate while the entry exists, so a copied manager can only hold this entry's clone.
                TraitManager now = description.TraitManager;
                if (now != null && !object.ReferenceEquals(now, manager))
                {
                    Dictionary<ulong, Trait> copied = DeathManagement.TraitValues(now);
                    if (copied != null && copied.Remove(DeathManagement.Unlucky)) Outcome += "+replacement_removed";
                    else Outcome += "+replacement_clean";
                }
            }
            finally { DeathManagement.Unmark(id); }
        }
    }

    // Diagnostic-only wrapper that records when EA's situation callbacks fire; never installed without a recorder.
    internal sealed class ReapingProbe
    {
        private readonly long correlation;
        private readonly Sim victim;
        private readonly SimDescription description;
        private readonly Callback completion, failure;

        private ReapingProbe(long id, Sim target, Callback done, Callback failed)
        {
            correlation = id;
            victim = target;
            description = target == null ? null : target.SimDescription;
            completion = done;
            failure = failed;
        }

        internal static InteractionObjectPair Wrap(InteractionObjectPair pair, long id, Sim target, InteractionDefinition native)
        {
            if (!ArcanaEvents.Wants(DeathManagement.Category) || pair == null || pair.GetType() != typeof(IopWithCallbacks)) return pair;
            ReapingSeams seams = DeathManagement.Seams;
            if (seams == null) return pair;
            Callback start = (Callback)seams.Start.GetValue(pair);
            ReapingProbe probe = new ReapingProbe(id, target, (Callback)seams.Completion.GetValue(pair), (Callback)seams.Failure.GetValue(pair));
            return new IopWithCallbacks(native, pair.Target, start, probe.Completed, probe.Failed);
        }

        private void Completed(Sim actor, float x) { Record("reap.callback_completed", actor); if (completion != null) completion(actor, x); }

        private void Failed(Sim actor, float x) { Record("reap.callback_failed", actor); if (failure != null) failure(actor, x); }

        private void Record(string name, Sim actor)
        {
            if (!ArcanaEvents.On) return;
            GrimReaperSituation situation = actor == null ? null : ServiceSituation.FindServiceSituationInvolving(actor) as GrimReaperSituation;
            ArcanaEvents.Write(DeathManagement.Category, name, correlation, "victim", ArcanaEvents.Who(victim),
                "alive", description != null && description.DeathStyle == SimDescription.DeathType.None && !description.IsGhost,
                "graves", DeathManagement.GraveList(description), "last_grave", situation == null ? "none" : DeathManagement.ObjectId(situation.LastGraveCreated),
                "situation", DeathManagement.Identity(situation), "state", situation == null || situation.Child == null ? "-" : situation.Child.GetType().Name);
        }
    }
}
