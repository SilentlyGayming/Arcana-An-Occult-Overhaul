namespace Sims3.Gameplay.Objects.Arcana
{
    using global::System;
    using global::Arcana;
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.ObjectComponents;
    using global::Sims3.Gameplay.Objects.Decorations.Mimics;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;

    [Persistable]
    public class GrandioseGrimoire : SculptureFloorModern
    {
        private ulong mOwnerId;
        private string mOwnerName;
        [Persistable(false)] private VisualEffect mStudyCandle;
        internal void LightStudyCandle()
        {
            if (mStudyCandle != null || HasBeenDestroyed) return;
            VisualEffect candle = null;
            bool startAttempted = false;
            try
            {
                candle = VisualEffect.Create("ep7CandleStationStart_main");
                if (candle == null) { CandleFailure("create"); return; }
                bool attached = candle.ParentTo(this, Slot.FXJoint_0);
                if (!attached) { CandleFailure("attach"); return; }
                startAttempted = true;
                bool started = candle.Start();
                if (!started) { CandleFailure("start"); return; }

                mStudyCandle = candle;
                candle = null;
            }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Grimoire candle start", error); }
            finally { ReleaseCandleEffect(candle, startAttempted); }
        }
        private static void CandleFailure(string stage)
        {
            JournalBootstrap.ReportOnce("Grimoire candle " + stage,
                new InvalidOperationException("Native candle effect operation did not succeed: " + stage));
        }
        // Always dispose the effect, even when stopping it fails or resets the Sim.
        private static bool ReleaseCandleEffect(VisualEffect effect, bool stop)
        {
            if (effect == null) return false;
            bool released = true;
            try
            {
                if (stop)
                {
                    if (!effect.Stop(VisualEffect.TransitionType.SoftTransition)) { released = false; CandleFailure("stop"); }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception error) { released = false; JournalBootstrap.ReportOnce("Grimoire candle stop", error); }
            finally
            {
                try { effect.Dispose(); }
                catch (ResetException) { throw; }
                catch (Exception error) { released = false; JournalBootstrap.ReportOnce("Grimoire candle dispose", error); }
            }
            return released;
        }
        internal void ExtinguishStudyCandle() { StopStudyCandle(true); }
        private void StopStudyCandle(bool smoke)
        {
            VisualEffect candle = mStudyCandle;
            mStudyCandle = null;

            if (ReleaseCandleEffect(candle, true) && smoke && !HasBeenDestroyed && InWorld && !InInventory)
                EmitCandleSmoke();
        }
        private void EmitCandleSmoke()
        {
            VisualEffect effect = null;
            bool startAttempted = false;
            try
            {
                effect = VisualEffect.Create("ep7CandleStationStop_main");
                if (effect == null) { CandleFailure("smoke create"); return; }
                bool attached = effect.ParentTo(this, Slot.FXJoint_0);
                if (!attached) { CandleFailure("smoke attach"); return; }
                // Use the native one-shot smoke transition and check that it starts before handing it
                // to the engine.
                startAttempted = true;
                bool started = effect.Start(VisualEffect.TransitionType.HardTransition, false);
                if (!started) { CandleFailure("smoke start"); return; }
                effect.SetAutoDestroy(true);
                effect = null;
            }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Grimoire candle smoke", error); }
            finally { ReleaseCandleEffect(effect, startAttempted); }
        }
        public override void Dispose()
        {
            try { StopStudyCandle(false); }
            finally { base.Dispose(); }
        }

        public override void OnStartup()
        {
            base.OnStartup();
            SetGeometryState("pageOn"); // A save made during a hidden reset must not load with its page missing.
            // The native item component keeps inventory and dragging checks intact.
            if (ItemComp == null) AddComponent<ItemComponent>(new object[] { ItemComponent.SimInventoryItem });
            RemoveAllInteractions();
            AddInteraction(ExamineGrimoire.Singleton);
            AddInteraction(ClaimGrimoire.Singleton);
            AddInteraction(UnclaimGrimoire.Singleton);
            if (ItemComp != null && !EnchantObject.Has(ItemComp.InteractionsInventory, UnclaimGrimoire.Singleton))
                AddInventoryInteraction(UnclaimGrimoire.Singleton);
            AddInteraction(OpenOwnedGrimoire.Singleton);
            AddInteraction(StudyOwnedGrimoire.Singleton);
            AddInteraction(ResearchOwnedGrimoire.Singleton);
        }
        public override bool IsLiveDraggingEnabled() { return !InUse; }

        public override bool CanBeSold() { return Unclaimed && base.CanBeSold(); }
        internal bool Eligible(Sim actor) { return SpellStudy.TrackFor(actor)!=null; }
        internal bool Unclaimed { get { return mOwnerId==0; } }
        internal bool Owns(Sim actor) { return actor!=null && actor.SimDescription!=null && mOwnerId!=0 && actor.SimDescription.SimDescriptionId==mOwnerId; }
        internal bool CanUse(Sim actor) { return Eligible(actor) && (Unclaimed || Owns(actor)); }
        internal bool Claim(Sim actor)
        {
            return Claim(actor, false);
        }
        // Starting inventory is imported before native occult restoration finishes.
        // Only provisioning may use EA's imported hidden occult identity here.
        internal bool Claim(Sim actor, bool starting)
        {
            if (!Unclaimed || actor == null || actor.SimDescription == null
                || !(Eligible(actor) || (starting && GrimoireSupply.HasStartingCasterIdentity(actor)))) return false;
            mOwnerId=actor.SimDescription.SimDescriptionId; mOwnerName=actor.SimDescription.FirstName; return true;
        }
        // Ownership, rather than occult eligibility, controls relinquishment. A Sim
        // who lost their occult status can still release their own book.
        internal bool CanUnclaim(Sim actor)
        {
            return Owns(actor) && !HasBeenDestroyed && !InUse
                && (InInventory ? actor.Inventory != null && actor.Inventory.Contains(this) : InWorld);
        }
        internal bool Unclaim(Sim actor)
        {
            if (!CanUnclaim(actor)) return false;
            mOwnerId = 0;
            mOwnerName = null;

            return true;
        }
        public override string GetLocalizedName()
        {
            if (Unclaimed) return JournalText.Get("Arcana.Grimoire.UnclaimedName");
            SimDescription owner=SimDescription.Find(mOwnerId);
            if (owner!=null) mOwnerName=owner.FirstName;
            return JournalText.Format("Arcana.Grimoire.OwnedName", string.IsNullOrEmpty(mOwnerName)?JournalText.Get("Arcana.Grimoire.UnknownOwner"):mOwnerName);
        }
        public override string ToTooltipString() { return GetLocalizedName(); }
        // The native hover trigger returns no tooltip; the Grimoire supplies its own.
        public override Sims3.UI.Tooltip CreateTooltip(Vector2 mousePosition, Sims3.UI.WindowBase mousedOverWindow, ref Vector2 tooltipCoords)
        {
            base.CreateTooltip(mousePosition, mousedOverWindow, ref tooltipCoords);
            string enchanted = EnchantmentText.Tooltip(this);
            return new Sims3.UI.SimpleTextTooltip(String.IsNullOrEmpty(enchanted) ? GetLocalizedName() : enchanted);
        }
        internal void StopBook()
        {
            try
            {
                if (!HasBeenDestroyed) { Animation.StopAllAnimation(ObjectId); ResetBindPose(); SetGeometryState("pageOn"); }
            }
            // Normal completion/cancellation emits smoke at FinishMachine. Emergency cleanup
            // only stops/disposes the effect, even if animation or geometry reset fails.
            finally { StopStudyCandle(false); }
        }
        internal static bool Available(Sim actor,GrandioseGrimoire target)
        { return actor!=null && target!=null && !target.HasBeenDestroyed && target.InWorld && !target.InInventory && (!target.InUse || target.IsActorUsingMe(actor)); }
        internal static bool Approach(Sim actor,GrandioseGrimoire target)
        { return actor.RouteToSlot(target,Slot.RoutingSlot_0); }
    }

    public abstract class GrimoireInteraction : Interaction<Sim,GrandioseGrimoire>
    {
        private const uint ReadingSettled = 0x7201;

        // Open Grimoire opens the journal even if the event never arrives (simulated minutes in the loop).
        private const float ReadingFallbackMinutes = 4f;
        protected abstract int Mode { get; }
        [Persistable(false)] private SpellResearchSession research;
        [Persistable(false)] private GrimoireReadingSession reading;
        [Persistable(false)] private bool readingStarted, machineReady, exited, playing;
        public override ThumbnailKey GetIconKey() { return OccultActionIcons.Thumbnail(Actor); }
        private bool Allowed()
        { return GrandioseGrimoire.Available(Actor,Target) && (Mode==0 ? !Target.CanUse(Actor) : Target.CanUse(Actor)); }
        protected override bool Run()
        {
            if (!Allowed()) return false;
            if (Mode==1) return Target.Claim(Actor);
            if (Mode>=3 && !SpellResearchSession.HasEligible(Actor,Mode==4)) return false;
            if (!GrandioseGrimoire.Approach(Actor,Target) || !Allowed()) return false;
            StandardEntry(); playing=true;
            try
            {
                AcquireStateMachine("arcana_grandiosegrimoire");
                SetActor("x",Actor);SetActor("arcanaGrimoire",Target);
                EnterState("x","Enter");machineReady=true;
                bool result;
                if (Mode==0)
                {
                    Request("Examine");
                    result=!Actor.HasExitReason(ExitReason.Default);
                }
                else
                {
                    if (Mode==2) { reading=new GrimoireReadingSession(Actor); reading.Closed=OnJournalClosed; AddPersistentScriptEventHandler(ReadingSettled,OnReadingSettled); }
                    else
                    {
                        research=new SpellResearchSession(Actor,Mode==4); research.Begin();
                        AddPersistentScriptEventHandler(0x7202, HidePage);
                        AddPersistentScriptEventHandler(0x7203, ShowPage);
                        Target.LightStudyCandle();
                    }
                    if (Mode==2)
                    {
                        Request("StudyStart");
                        Request("Reading");
                        DoLoop(ExitReason.Default & ~ExitReason.MaxSkillPointsReached,new InsideLoopFunction(StudyLoop),mCurrentStateMachine);
                    }
                    else RunResearch();
                    result=Mode==2 || research.Discovered;
                }
                ReleaseTransient();
                FinishMachine();
                return result;
            }
            finally
            {
                try { ReleaseTransient(); }
                finally
                {
                    playing=false;
                    try { if (Target!=null) Target.StopBook(); }
                    finally { StandardExit(); }
                }
            }
        }
        // Request each finite animation segment explicitly so random native branches cannot strand the
        // sequence.
        private static readonly string[][] ResearchVariants = {
            new string[] { "StudyLoop1", "StudyLoop1b", "StudyLoop1c" },
            new string[] { "StudyLoop2", "StudyLoop2b", "StudyLoop2c" }
        };
        private bool ResearchInterrupted()
        {
            return Actor==null || Actor.HasBeenDestroyed || !Allowed()
                || Actor.HasExitReason(ExitReason.Default & ~ExitReason.MaxSkillPointsReached);
        }
        private bool OwnsPageCallback(StateMachineClient client)
        { return playing && client != null && client == mCurrentStateMachine && Target != null && !Target.HasBeenDestroyed; }
        private void HidePage(StateMachineClient client,IEvent evt)
        { if (OwnsPageCallback(client) && !exited) { Target.SetGeometryState("pageOff"); } }
        private void ShowPage(StateMachineClient client,IEvent evt)
        { if (OwnsPageCallback(client)) { Target.SetGeometryState("pageOn"); } }
        private void RunResearch()
        {
            long start=SimClock.CurrentTicks;
            Request("StudyStart");
            while (!ResearchInterrupted())
            {
                Request("Study");
                if (!AdvanceResearch(start)) break;
                string[] variant=RandomUtil.GetRandomObjectFromList<string[]>(ResearchVariants);
                foreach (string segment in variant)
                {
                    if (ResearchInterrupted()) return;
                    Request(segment);
                    if (!AdvanceResearch(start)) return;
                }
                // Yield even if a native request completes without advancing the simulation clock.
                Simulator.Sleep(0);
            }
        }
        private bool AdvanceResearch(long start)
        {
            if (ResearchInterrupted()) return false;
            float elapsed=SimClock.ConvertFromTicks(SimClock.CurrentTicks-start, TimeUnit.Minutes);
            if (research!=null && research.Advance(elapsed)) return true;
            Actor.AddExitReason(ExitReason.Finished);
            return false;
        }
        // Request Exit after cancellation so both actors play StudyStop; resets and deleted actors
        // skip it.
        private void FinishMachine()
        {
            if (!machineReady || exited || Target==null || Target.HasBeenDestroyed || Actor==null || Actor.HasBeenDestroyed) return;
            exited=true;
            // Begin the existing native extinguish/smoke at the start of the
            // exit pair, not after the Sim has completed StudyStop.
            if (Mode>=3) Target.ExtinguishStudyCandle();
            Request("Exit");
        }
        private void Request(string state)
        {
            if (Mode>=3) mCurrentStateMachine.RequestState(true,"x",state);
            else AnimateSim(state);
        }

        private void OnJournalClosed()
        {
            GrimoireReadingSession current = reading;
            JournalBootstrap.RunLater(delegate { if (playing && current != null && reading == current && Actor!=null && !Actor.HasBeenDestroyed) Actor.AddExitReason(ExitReason.Finished); });
        }
        private void StudyLoop(StateMachineClient client,LoopData loop)
        {
            if (!Allowed()) { Actor.AddExitReason(ExitReason.Finished); return; }
            if (reading!=null)
            {
                if (!readingStarted && loop.mLifeTime>ReadingFallbackMinutes) BeginReading();
                if (readingStarted && !reading.Active) Actor.AddExitReason(ExitReason.Finished);
                return;
            }
        }
        private void OnReadingSettled(StateMachineClient client,IEvent evt) { if (client == mCurrentStateMachine && playing && !exited) BeginReading(); }
        private void BeginReading()
        {
            if (reading==null || readingStarted || !playing) return;
            readingStarted=true;

            JournalBootstrap.BeginGrimoireReading(reading);
        }
        private void ReleaseTransient()
        {
            GrimoireReadingSession old = reading; reading = null;
            try { if(old!=null){old.Dispose();} }
            finally { if(research!=null){research.End();research=null;} }
        }
        public override void Cleanup()
        {
            try { ReleaseTransient(); }
            finally
            {
                bool wasPlaying = playing; playing = false;
                try { if(wasPlaying && Target!=null) Target.StopBook(); }
                finally { base.Cleanup(); }
            }
        }
    }

    public sealed class ExamineGrimoire : GrimoireInteraction
    {
        protected override int Mode { get { return 0; } }
        public static readonly InteractionDefinition Singleton=new Definition();
        public sealed class Definition : InteractionDefinition<Sim,GrandioseGrimoire,ExamineGrimoire>, IHasTraitIcon, IHasMenuPathIcon
        {
            public ResourceKey GetTraitIcon(Sim actor,GameObject target){return OccultActionIcons.For(actor);}
            public ResourceKey GetPathIcon(Sim actor,GameObject target){return OccultActionIcons.For(actor);}
            protected override string GetInteractionName(Sim actor,GrandioseGrimoire target,InteractionObjectPair pair){return JournalText.Get("Arcana.Grimoire.Examine");}
            protected override bool Test(Sim actor,GrandioseGrimoire target,bool autonomous,ref GreyedOutTooltipCallback tooltip)
            {
                if(autonomous || !GrandioseGrimoire.Available(actor,target)) return false;
                return !target.CanUse(actor);
            }
        }
    }

    public sealed class ClaimGrimoire : GrimoireInteraction
    {
        protected override int Mode { get { return 1; } }
        public static readonly InteractionDefinition Singleton=new Definition();
        public sealed class Definition : InteractionDefinition<Sim,GrandioseGrimoire,ClaimGrimoire>, IHasTraitIcon, IHasMenuPathIcon
        {
            public ResourceKey GetTraitIcon(Sim actor,GameObject target){return OccultActionIcons.For(actor);}
            public ResourceKey GetPathIcon(Sim actor,GameObject target){return OccultActionIcons.For(actor);}
            protected override string GetInteractionName(Sim actor,GrandioseGrimoire target,InteractionObjectPair pair){return JournalText.Get("Arcana.Grimoire.Claim");}
            protected override bool Test(Sim actor,GrandioseGrimoire target,bool autonomous,ref GreyedOutTooltipCallback tooltip)
            {
                if(autonomous || !GrandioseGrimoire.Available(actor,target)) return false;
                if(!target.CanUse(actor))return false;
                return target.Unclaimed;
            }
        }
    }

    public sealed class UnclaimGrimoire : ImmediateInteraction<Sim,GrandioseGrimoire>
    {
        public static readonly InteractionDefinition Singleton = new Definition();
        protected override bool Run() { return Target != null && Target.Unclaim(Actor); }
        public sealed class Definition : ImmediateInteractionDefinition<Sim,GrandioseGrimoire,UnclaimGrimoire>, IHasTraitIcon, IHasMenuPathIcon
        {
            public ResourceKey GetTraitIcon(Sim actor, GameObject target) { return OccultActionIcons.For(actor); }
            public ResourceKey GetPathIcon(Sim actor, GameObject target) { return OccultActionIcons.For(actor); }
            protected override string GetInteractionName(Sim actor, GrandioseGrimoire target, InteractionObjectPair pair)
            { return JournalText.Get("Arcana.Grimoire.Unclaim"); }
            protected override bool Test(Sim actor, GrandioseGrimoire target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            { return !autonomous && target != null && target.CanUnclaim(actor); }
        }
    }

    public sealed class OpenOwnedGrimoire : GrimoireInteraction
    {
        protected override int Mode { get { return 2; } }
        public static readonly InteractionDefinition Singleton=new Definition();
        public sealed class Definition : InteractionDefinition<Sim,GrandioseGrimoire,OpenOwnedGrimoire>, IHasTraitIcon, IHasMenuPathIcon
        {
            public ResourceKey GetTraitIcon(Sim actor,GameObject target){return OccultActionIcons.For(actor);}
            public ResourceKey GetPathIcon(Sim actor,GameObject target){return OccultActionIcons.For(actor);}
            protected override string GetInteractionName(Sim actor,GrandioseGrimoire target,InteractionObjectPair pair){return JournalText.Get("Arcana.Grimoire.Open");}
            protected override bool Test(Sim actor,GrandioseGrimoire target,bool autonomous,ref GreyedOutTooltipCallback tooltip)
            {
                if(autonomous || !GrandioseGrimoire.Available(actor,target)) return false;
                if(!target.CanUse(actor))return false;
                return true;
            }
        }
    }

    public sealed class StudyOwnedGrimoire : GrimoireInteraction
    {
        protected override int Mode { get { return 3; } }
        public static readonly InteractionDefinition Singleton=new Definition();
        public sealed class Definition : InteractionDefinition<Sim,GrandioseGrimoire,StudyOwnedGrimoire>, IHasTraitIcon, IHasMenuPathIcon
        {
            public ResourceKey GetTraitIcon(Sim actor,GameObject target){return OccultActionIcons.For(actor);}
            public ResourceKey GetPathIcon(Sim actor,GameObject target){return OccultActionIcons.For(actor);}
            protected override string GetInteractionName(Sim actor,GrandioseGrimoire target,InteractionObjectPair pair){return JournalText.Get("Arcana.Station.StudySpells");}
            protected override bool Test(Sim actor,GrandioseGrimoire target,bool autonomous,ref GreyedOutTooltipCallback tooltip)
            {
                if(autonomous || !GrandioseGrimoire.Available(actor,target)) return false;
                if(!target.CanUse(actor))return false;
                if(!SpellResearchSession.HasEligible(actor,false)){tooltip=delegate{return JournalText.Get("Arcana.Study.NoEligible");};return false;}
                return true;
            }
        }
    }

    public sealed class ResearchOwnedGrimoire : GrimoireInteraction
    {
        protected override int Mode { get { return 4; } }
        public static readonly InteractionDefinition Singleton=new Definition();
        public sealed class Definition : InteractionDefinition<Sim,GrandioseGrimoire,ResearchOwnedGrimoire>, IHasTraitIcon, IHasMenuPathIcon
        {
            public ResourceKey GetTraitIcon(Sim actor,GameObject target){return OccultActionIcons.For(actor);}
            public ResourceKey GetPathIcon(Sim actor,GameObject target){return OccultActionIcons.For(actor);}
            protected override string GetInteractionName(Sim actor,GrandioseGrimoire target,InteractionObjectPair pair){return JournalText.Get("Arcana.Station.ResearchEnchantments");}
            protected override bool Test(Sim actor,GrandioseGrimoire target,bool autonomous,ref GreyedOutTooltipCallback tooltip)
            {
                if(autonomous || !GrandioseGrimoire.Available(actor,target)) return false;
                if(!target.CanUse(actor))return false;
                if(!EnchantmentKnowledge.IsFairy(actor))return false;
                if(!EnchantmentKnowledge.CanResearch(actor)){tooltip=null;return false;}
                if(!SpellResearchSession.HasEligible(actor,true)){tooltip=delegate{return JournalText.Get("Arcana.EnchantmentResearch.NoEligible");};return false;}
                return true;
            }
        }
    }
}

namespace Arcana
{
    using global::System;
    using global::System.Collections.Generic;
    using global::Sims3.Gameplay;
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.EventSystem;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Objects.Alchemy;
    using global::Sims3.Gameplay.Objects.Arcana;
    using global::Sims3.SimIFace;
    using global::Sims3.UI.Hud;

    public sealed class OpenGrimoire : StudySpells
    {
        public new static readonly InteractionDefinition Singleton = new Definition();
        protected override bool OpensGrimoire { get { return true; } }
        public new sealed class Definition : InteractionDefinition<Sim, AlchemyStation, OpenGrimoire>, IHasTraitIcon, IHasMenuPathIcon
        {
            protected override string GetInteractionName(Sim actor, AlchemyStation target, InteractionObjectPair pair)
            { return JournalText.Get("Arcana.Grimoire.Open"); }
            public ResourceKey GetTraitIcon(Sim actor, GameObject target) { return OccultActionIcons.For(actor); }
            public ResourceKey GetPathIcon(Sim actor, GameObject target) { return OccultActionIcons.For(actor); }
            protected override bool Test(Sim actor, AlchemyStation target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            { return !autonomous && target != null && !target.HasBeenDestroyed && MagicCasters.IsCaster(actor); }
        }
    }

    internal sealed class GrimoireReadingSession : IDisposable
    {
        internal readonly Sim Actor;
        internal JournalWindow Window;
        internal bool Pending = true, Cancelled, ClosedByMenu;
        internal JournalAction Closed;
        internal GrimoireReadingSession(Sim actor)
        {
            Actor = actor;
        }

        internal bool Active
        {
            get
            {
                return !Cancelled && (Pending || (Window != null && Window.IsOpen && Window.CurrentActor == Actor));
            }
        }

        internal void OnClosed()
        {
            if (Cancelled)
                return;
            Cancelled = true;
            ClosedByMenu = true;
            JournalAction closed = Closed;
            Closed = null;
            if (closed != null)
                closed();
        }

        public void Dispose()
        {
            Closed = null;
            Cancelled = true;
            Pending = false;
            JournalWindow close = Window;
            Window = null;
            if (close != null)
            {
                close.ReadingClosed -= OnClosed;
                JournalBootstrap.Close(close);
            }
        }
    }

    internal static class GrimoireSupply
    {
        internal const string GrantedKey = "grimoire.conversion.granted";
        private static readonly Dictionary<ulong, bool> pending = new Dictionary<ulong, bool>();
        private static readonly Dictionary<ulong, uint> additions = new Dictionary<ulong, uint>();

        internal static ListenerAction ObserveOccultAddition(Event args)
        {
            BeAnOccultEvent added = args as BeAnOccultEvent;
            Sim actor = args.Actor as Sim;
            if (added != null && actor != null && actor.SimDescription != null)
                additions[actor.SimDescription.SimDescriptionId] = added.OccultType;
            return ListenerAction.Keep;
        }

        internal static bool ConsumeConversion(Sim actor)
        {
            if (actor == null || actor.SimDescription == null) return false;
            ulong id = actor.SimDescription.SimDescriptionId;
            uint type;
            if (!additions.TryGetValue(id, out type)) return false;
            additions.Remove(id);
            return type == (uint)OccultTypes.Witch || type == (uint)OccultTypes.Fairy || type == (uint)OccultTypes.Genie;
        }

        internal static void Clear() { additions.Clear(); pending.Clear(); }

        private const string Ineligible = "";

        // Selection follows inventory import; earlier setup can have its newly granted books replaced.
        internal static Household StartingHousehold()
        {
            Sim next = GameStates.sNextSimToSelect;
            return next != null && !next.HasBeenDestroyed ? next.Household : Household.ActiveHousehold;
        }

        internal static void ReconcileStartingBooks(Household household)
        {
            if (household == null || GameStates.IsOnVacation || GameStates.IsStartingVacation) return;
            foreach (SimDescription description in new List<SimDescription>(household.AllSimDescriptions))
            {
                if (description == null) continue;
                try { GrantForCas(description.CreatedSim, household); }
                catch (ResetException) { throw; }
                catch (Exception error) { JournalBootstrap.ReportOnce("Supplying CAS starting grimoire", error); }
            }
        }

        // CAS imports occult traits before restoring the occult type.
        internal static bool HasStartingCasterIdentity(Sim actor)
        {
            if (actor == null || actor.SimDescription == null || actor.OccultManager == null) return false;
            return MagicCasters.IsCaster(actor)
                || (actor.SimDescription.TraitManager != null
                    && (actor.OccultManager.HasOccultTrait(OccultTypes.Witch)
                        || actor.OccultManager.HasOccultTrait(OccultTypes.Fairy)
                        || actor.OccultManager.HasOccultTrait(OccultTypes.Genie)));
        }

        internal static string GrantForCas(Sim actor, Household household)
        {
            if (actor == null || actor.HasBeenDestroyed || actor.SimDescription == null
                || actor.SimDescription.CreatedSim != actor || !actor.SimDescription.WasCasCreated
                || !HasStartingCasterIdentity(actor)) return Ineligible;
            if (household == null || actor.SimDescription.Household != household
                || GameStates.IsOnVacation || GameStates.IsStartingVacation) return Ineligible;
            if (GameStates.TravelerIds != null && GameStates.TravelerIds.Contains(actor.SimDescription.SimDescriptionId)) return Ineligible;
            return Supply(actor, true);
        }

        private static bool OwnsInInventory(Sim actor, Inventory inventory)
        {
            if (inventory == null) return false;
            foreach (GrandioseGrimoire owned in inventory.FindAll<GrandioseGrimoire>(false))
                if (owned != null && !owned.HasBeenDestroyed && owned.Owns(actor)) return true;
            return false;
        }

        private static bool AlreadyOwnsBook(Sim actor)
        {
            if (OwnsInInventory(actor, actor.Inventory)) return true;
            foreach (GrandioseGrimoire owned in Sims3.Gameplay.Queries.GetObjects<GrandioseGrimoire>())
                if (owned != null && !owned.HasBeenDestroyed && owned.Owns(actor)) return true;

            Household household = actor.SimDescription.Household;
            if (household != null)
            {
                if (household.SharedFamilyInventory != null && OwnsInInventory(actor, household.SharedFamilyInventory.Inventory)) return true;
                foreach (SimDescription member in household.AllSimDescriptions)
                    if (member != null && member.CreatedSim != null && member.CreatedSim != actor
                        && OwnsInInventory(actor, member.CreatedSim.Inventory)) return true;
            }
            return false;
        }

        // Use the packaged object's native factory so its model and components initialize.
        private static readonly ResourceKey BookKey = new ResourceKey(0x1683C1D7DC4204AEUL, 0x319E4F1D, 0x70000000);

        internal static bool GrantForConversion(Sim actor)
        {
            return Supply(actor, false) == null;
        }

        private static string Supply(Sim actor, bool starting)
        {
            if (actor == null || actor.HasBeenDestroyed || actor.SimDescription == null) return "no instantiated Sim";
            if (actor.Inventory == null) return "no inventory";
            if (!(starting ? HasStartingCasterIdentity(actor) : MagicCasters.IsCaster(actor))) return "not a caster";
            ulong id = actor.SimDescription.SimDescriptionId;

            SpellKnowledgeSkill state = SpellKnowledge.Read(actor.SimDescription, false);

            if (state != null && state.Value(GrantedKey) > 0f) return null;
            if (pending.ContainsKey(id)) return "grant already in progress";
            pending[id] = true;
            GameObject created = null;
            bool kept = false;
            try
            {
                if (!AlreadyOwnsBook(actor))
                {
                    created = GlobalFunctions.CreateObjectOutOfWorld(BookKey) as GameObject;
                    GrandioseGrimoire book = created as GrandioseGrimoire;
                    if (book == null) throw new InvalidOperationException("The private Grimoire factory did not initialize GrandioseGrimoire.");
                    if (!book.Claim(actor, starting)) throw new InvalidOperationException("The new Grimoire could not be claimed by its recipient.");
                    // Same native insertion helper as GrantMagicWand and other default objects.
                    // It destroys the object on refusal, so do not destroy it a second time.
                    if (!actor.TryAddObjectToInventory(book))
                    {
                        created = null;
                        throw new InvalidOperationException("The recipient inventory refused the new Grimoire.");
                    }
                    kept = true;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception error)
            {
                JournalBootstrap.ReportOnce("Supplying claimed conversion grimoire", error);
                return error.GetType().Name + ": " + error.Message;
            }
            finally
            {
                pending.Remove(id);

                if (!kept && created != null && !created.HasBeenDestroyed && !created.InInventory) created.Destroy();
            }
            Record(actor.SimDescription);
            return null;
        }

        private static void Record(SimDescription description)
        {
            try
            {
                SpellKnowledgeSkill state = SpellKnowledge.Read(description, true);
                if (state != null) state.SetValue(GrantedKey, 1f);
            }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Recording a supplied Grimoire", error); }
        }
    }
}
