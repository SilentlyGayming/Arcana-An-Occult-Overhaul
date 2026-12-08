namespace Sims3.Gameplay.Objects.Arcana
{
    using global::System;
    using global::Sims3.Gameplay;
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.ObjectComponents;
    using global::Sims3.Gameplay.Objects.Decorations.Mimics;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;
    using global::SupernaturalExpanded.Journal;

    [Persistable]
    public class GrandioseGrimoire : SculptureFloorModern
    {
        private ulong mOwnerId;
        private string mOwnerName;
        [Persistable(false)] private VisualEffect mStudyCandle;
        internal void LightStudyCandle()
        {
            if (mStudyCandle != null || HasBeenDestroyed) return;
            mStudyCandle = VisualEffect.Create("ep7CandleStationStart_main");
            if (mStudyCandle != null) { mStudyCandle.ParentTo(this, Slot.FXJoint_0); mStudyCandle.Start(); }
        }
        internal void ExtinguishStudyCandle() { StopStudyCandle(true); }
        private void StopStudyCandle(bool smoke)
        {
            VisualEffect candle = mStudyCandle; mStudyCandle = null;
            if (candle == null) return;
            try { candle.Stop(VisualEffect.TransitionType.SoftTransition); }
            finally { candle.Dispose(); }
            if (smoke && !HasBeenDestroyed) VisualEffect.FireOneShotEffect("ep7CandleStationStop_main", this, Slot.FXJoint_0, VisualEffect.TransitionType.SoftTransition);
        }
        public override void Dispose()
        {
            try { StopStudyCandle(false); }
            finally { base.Dispose(); }
        }
        internal const string Examine="examine", StudyStart="study_start", StudyLoop1="study_loop01", StudyLoop2="study_loop02", StudyStop="study_stop";
        public override void OnStartup()
        {
            base.OnStartup();
            SetGeometryState("pageOn"); // A save made during a hidden reset must not load with its page missing.
            // Same native item component used by portable magical objects. Native
            // hand-tool home-lot, reference-list and in-use guards remain in force.
            if (ItemComp == null) AddComponent<ItemComponent>(new object[] { ItemComponent.SimInventoryItem });
            RemoveAllInteractions();
            AddInteraction(ExamineGrimoire.Singleton);
            AddInteraction(ClaimGrimoire.Singleton);
            AddInteraction(OpenOwnedGrimoire.Singleton);
            AddInteraction(StudyOwnedGrimoire.Singleton);
            AddInteraction(ResearchOwnedGrimoire.Singleton);
        }
        public override bool IsLiveDraggingEnabled() { return !InUse; }
        internal bool Eligible(Sim actor) { return SpellStudy.TrackFor(actor)!=null; }
        internal bool Unclaimed { get { return mOwnerId==0; } }
        internal bool Owns(Sim actor) { return actor!=null && actor.SimDescription!=null && mOwnerId!=0 && actor.SimDescription.SimDescriptionId==mOwnerId; }
        internal bool CanUse(Sim actor) { return Eligible(actor) && (Unclaimed || Owns(actor)); }
        internal bool Claim(Sim actor)
        {
            if (!Unclaimed || !Eligible(actor) || actor.SimDescription==null) return false;
            mOwnerId=actor.SimDescription.SimDescriptionId; mOwnerName=actor.SimDescription.FirstName; return true;
        }
        public override string GetLocalizedName()
        {
            if (Unclaimed) return JournalText.Get("Arcana.Grimoire.UnclaimedName");
            SimDescription owner=SimDescription.Find(mOwnerId);
            if (owner!=null) mOwnerName=owner.FirstName;
            return JournalText.Format("Arcana.Grimoire.OwnedName", string.IsNullOrEmpty(mOwnerName)?JournalText.Get("Arcana.Grimoire.UnknownOwner"):mOwnerName);
        }
        public override string ToTooltipString() { return GetLocalizedName(); }
        // GameObject.CreateTooltip only fires the hover trigger and returns null, so objects show no hover name
        // unless they build one (as cars and Sims do). The overrides above alone never reach the screen.
        public override Sims3.UI.Tooltip CreateTooltip(Vector2 mousePosition, Sims3.UI.WindowBase mousedOverWindow, ref Vector2 tooltipCoords)
        {
            base.CreateTooltip(mousePosition, mousedOverWindow, ref tooltipCoords);
            string enchanted = EnchantmentText.Tooltip(this);
            return new Sims3.UI.SimpleTextTooltip(String.IsNullOrEmpty(enchanted) ? GetLocalizedName() : enchanted);
        }
        internal void StopBook()
        {
            if (!HasBeenDestroyed) { Animation.StopAllAnimation(ObjectId); ResetBindPose(); SetGeometryState("pageOn"); }
            ExtinguishStudyCandle();
        }
        internal static bool Available(Sim actor,GrandioseGrimoire target)
        { return actor!=null && target!=null && !target.HasBeenDestroyed && target.InWorld && !target.InInventory && (!target.InUse || target.IsActorUsingMe(actor)); }
        internal static bool Approach(Sim actor,GrandioseGrimoire target)
        { return actor.RouteToSlot(target,Slot.RoutingSlot_0); }
    }
    public abstract class GrimoireInteraction : Interaction<Sim,GrandioseGrimoire>
    {
        // Script event in the reading beat (study_read, frame 6): the Sim has settled into the reading pose.
        private const uint ReadingSettled = 0x7201;
        // Every state of the machine, for the temporary GrimoireAnimLog diagnostics (state-entered events).
        private static readonly string[] States = { "Enter", "Examine", "StudyStart", "Study", "StudyLoop1", "StudyLoop1b",
            "StudyLoop1c", "StudyLoop2", "StudyLoop2b", "StudyLoop2c", "StudyReturn2a", "StudyReturn2b", "Reading",
            "StudyStop", "Exit" };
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
                Watch();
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
                    GrimoireDiagnostics.Log("loop ended");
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
                    try { Target.StopBook(); }
                    finally { playing=false; StandardExit(); }
                }
            }
        }
        // Each finite pair has a public state. Explicitly request every segment rather than
        // relying on the native graph to return from an internal random branch to its previous request.
        private static readonly string[][] ResearchVariants = {
            new string[] { "StudyLoop1", "StudyLoop1b", "StudyLoop1c" },
            new string[] { "StudyLoop2", "StudyLoop2b", "StudyLoop2c" }
        };
        private bool ResearchInterrupted()
        {
            return Actor==null || Actor.HasBeenDestroyed || !Allowed()
                || Actor.HasExitReason(ExitReason.Default & ~ExitReason.MaxSkillPointsReached);
        }
        private void HidePage(StateMachineClient client,IEvent evt) { if(Target!=null && !Target.HasBeenDestroyed) Target.SetGeometryState("pageOff"); }
        private void ShowPage(StateMachineClient client,IEvent evt) { if(Target!=null && !Target.HasBeenDestroyed) Target.SetGeometryState("pageOn"); }
        private void RunResearch()
        {
            long start=SimClock.CurrentTicks;
            Request("StudyStart");
            while (!ResearchInterrupted())
            {
                Request("Study");
                if (!AdvanceResearch(start)) break;
                string[] variant=ResearchVariants[RandomUtil.GetInt(0, ResearchVariants.Length-1)];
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
        // Exit is reached through the internal StudyStop pair (book and Sim return together); Examine goes straight
        // to Exit. Requested even after Cancel: only a reset or a deleted actor skips it.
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
            GrimoireDiagnostics.Log("request " + state);
            if (Mode>=3) mCurrentStateMachine.RequestState(true,"x",state);
            else AnimateSim(state);
            GrimoireDiagnostics.Log("returned " + state);
        }
        // Temporary diagnostics: native state-entered events and first/last-frame clip events of both actors.
        private void Watch()
        {
            if (!GrimoireDiagnostics.Enabled || mCurrentStateMachine==null) return;
            foreach (string name in States)
            {
                string state=name;
                mCurrentStateMachine.AddPersistentStateEnteredEventHandler(state,delegate { GrimoireDiagnostics.Log("entered " + state); });
            }
            foreach (uint id in GrimoireDiagnostics.EventIds())
                AddPersistentScriptEventHandler(id,GrimoireDiagnostics.OnClipEvent);
        }
        // Close button or Escape: end the loop on the next simulator tick so Study Stop starts at once.
        private void OnJournalClosed()
        {
            GrimoireDiagnostics.Log("journal closed");
            JournalBootstrap.RunLater(delegate { if (playing && Actor!=null && !Actor.HasBeenDestroyed) Actor.AddExitReason(ExitReason.Finished); });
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
            // Research progression is advanced by the explicit finite animation sequence.
        }
        private void OnReadingSettled(StateMachineClient client,IEvent evt) { BeginReading(); }
        private void BeginReading()
        {
            if (reading==null || readingStarted || !playing) return;
            readingStarted=true;
            GrimoireDiagnostics.Log("journal opening");
            // Opens the journal on the Grimoire page and pauses the game; the Sim and book freeze in the reading
            // pose. Closing it (button or Escape) resumes the previous speed and ends the loop into Study Stop.
            JournalBootstrap.BeginGrimoireReading(reading);
        }
        private void ReleaseTransient()
        {
            try { if(reading!=null){reading.Dispose();} }
            finally { if(research!=null){research.End();research=null;} }
        }
        public override void Cleanup()
        {
            try { ReleaseTransient(); }
            finally
            {
                try { if(playing && Target!=null){Target.StopBook();playing=false;} }
                finally {base.Cleanup();}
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
                if(!EnchantmentKnowledge.CanResearch(actor)){tooltip=delegate{return JournalText.Get("Arcana.Grimoire.TinkerRequired");};return false;}
                if(!SpellResearchSession.HasEligible(actor,true)){tooltip=delegate{return JournalText.Get("Arcana.EnchantmentResearch.NoEligible");};return false;}
                return true;
            }
        }
    }
}

namespace SupernaturalExpanded.Journal {
    using global::System;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;

internal sealed class GrimoireReadingSession : IDisposable {
internal readonly Sim Actor;
internal JournalWindow Window;
internal bool Pending=true,Cancelled,ClosedByMenu;
internal JournalAction Closed;
internal GrimoireReadingSession(Sim actor){Actor=actor;}
internal bool Active {get{return !Cancelled && (Pending || (Window!=null && Window.IsOpen && Window.CurrentActor==Actor));}}
// Close button or Escape: notifies the interaction, which ends its loop on the next tick and requests Exit
// (through Study Stop); the stop pair still plays because Exit is requested after the exit reason.
internal void OnClosed(){if(Cancelled)return;Cancelled=true;ClosedByMenu=true;JournalAction closed=Closed;Closed=null;if(closed!=null)closed();}
public void Dispose(){Closed=null;Cancelled=true;Pending=false;JournalWindow close=Window;Window=null;if(close!=null){close.ReadingClosed-=OnClosed;JournalBootstrap.Close(close);}}
}}

namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::Sims3.Gameplay;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.Gameplay.EventSystem;
    using global::Sims3.UI.Hud;
    using global::Sims3.Gameplay.Objects.Arcana;
    using global::Sims3.SimIFace;

    internal static class GrimoireSupply
    {
        private const string GrantedKey = "grimoire.conversion.granted";
        private static readonly Dictionary<ulong, bool> pending = new Dictionary<ulong, bool>();
        private static readonly Dictionary<ulong, uint> additions = new Dictionary<ulong, uint>();

        internal static ListenerAction ObserveOccultAddition(Event e)
        {
            BeAnOccultEvent added = e as BeAnOccultEvent;
            Sim actor = e.Actor as Sim;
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

        // Private OBJD already packaged by grimoire_object.py; create through the
        // native factory so the model, components and startup callbacks initialize.
        private static readonly ResourceKey BookKey = new ResourceKey(0x1683C1D7DC4204AEUL, 0x319E4F1D, 0x70000000);

        internal static bool GrantForConversion(Sim actor)
        {
            if (actor == null || actor.HasBeenDestroyed || actor.SimDescription == null
                || actor.Inventory == null || !MagicCasters.IsCaster(actor)) return false;
            ulong id = actor.SimDescription.SimDescriptionId;
            SpellKnowledgeSkill state = SpellKnowledge.Read(actor.SimDescription, true);
            if (state == null || state.Value(GrantedKey) > 0f || pending.ContainsKey(id)) return false;
            pending[id] = true;
            GameObject created = null;
            GrandioseGrimoire book = null;
            bool kept = false;
            try
            {
                foreach (GrandioseGrimoire owned in actor.Inventory.FindAll<GrandioseGrimoire>(false))
                    if (owned != null && !owned.HasBeenDestroyed && owned.Owns(actor))
                    {
                        state.SetValue(GrantedKey, 1f);
                        return true;
                    }
                created = GlobalFunctions.CreateObjectOutOfWorld(BookKey) as GameObject;
                book = created as GrandioseGrimoire;
                if (book == null) throw new InvalidOperationException("The private Grimoire factory did not initialize GrandioseGrimoire.");
                if (!book.Claim(actor)) throw new InvalidOperationException("The new Grimoire could not be claimed by its recipient.");
                if (!actor.Inventory.TryToAdd(book)) throw new InvalidOperationException("The recipient inventory refused the new Grimoire.");
                kept = true;
                state.SetValue(GrantedKey, 1f);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Supplying claimed conversion grimoire", error); return false; }
            finally
            {
                pending.Remove(id);
                // Only a fresh, unretained factory object is disposed here.
                if (!kept && created != null && !created.HasBeenDestroyed && !created.InInventory) created.Destroy();
            }
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Objects.Alchemy;
    using global::Sims3.SimIFace;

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
}
