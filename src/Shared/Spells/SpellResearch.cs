namespace SupernaturalExpanded.Journal
{
    using global::System;

    internal struct SpellResearchSettings
    {
        internal static readonly SpellResearchSettings Default = new SpellResearchSettings(30f, 25f, 0.40f, 1f, 0.5f, 0.5f, 10f, 25f, 20f);
        internal readonly float IntervalMinutes, DiscoveryChancePercent, ExperienceFraction;
        internal readonly float WitchSpeed, FairySpeed, GenieSpeed;
        internal readonly float WitchMasterBonusPercent, GenieAscendantBonusPercent, WitchingHourBonusPercent;

        internal SpellResearchSettings(float interval, float chance, float experience, float witch, float fairy, float genie,
            float masterBonus, float ascendantBonus, float nightBonus)
        {
            IntervalMinutes = Valid(interval, 30f, 1f, 1440f);
            DiscoveryChancePercent = Valid(chance, 25f, 0.01f, 100f);
            ExperienceFraction = Valid(experience, 0.40f, 0.001f, 1f);
            WitchSpeed = Valid(witch, 1f, 0.01f, 100f);
            FairySpeed = Valid(fairy, 0.5f, 0.01f, 100f);
            GenieSpeed = Valid(genie, 0.5f, 0.01f, 100f);
            WitchMasterBonusPercent = Valid(masterBonus, 10f, 0f, 1000f);
            GenieAscendantBonusPercent = Valid(ascendantBonus, 25f, 0f, 1000f);
            WitchingHourBonusPercent = Valid(nightBonus, 20f, 0f, 1000f);
        }

        private static float Valid(float value, float fallback, float minimum, float maximum)
        {
            return float.IsNaN(value) || float.IsInfinity(value) || value < minimum || value > maximum ? fallback : value;
        }

        internal static bool IsWitchingHour(float hour)
        {
            return hour >= 0f && hour < 4f;
        }

        internal float RankBonusPercent(CastingRules rules)
        {
            if (rules.Caster == CasterKind.Witch && rules.Rank >= Rank.Master) return WitchMasterBonusPercent;
            if (rules.Caster == CasterKind.Genie && rules.Rank >= Rank.Adept) return GenieAscendantBonusPercent;
            return 0f;
        }

        internal float Speed(CastingRules rules, bool night)
        {
            float baseline = rules.Caster == CasterKind.Witch ? WitchSpeed : rules.Caster == CasterKind.Fairy ? FairySpeed : GenieSpeed;
            float perk = rules.Caster == CasterKind.Witch && rules.WitchingHour && night ? 1f + WitchingHourBonusPercent / 100f : 1f;
            return baseline * (1f + RankBonusPercent(rules) / 100f) * perk;
        }
    }

    [Sims3.SimIFace.Persistable]
    internal struct SpellResearchClock
    {
        private float lastElapsed, previousRate, progress;

        internal void Start(float speed, float interval)
        {
            lastElapsed = 0f;
            progress = 0f;
            previousRate = speed / interval;
        }

        internal bool Advance(float elapsed, float speed, float interval)
        {
            if (float.IsNaN(elapsed) || float.IsInfinity(elapsed) || elapsed < lastElapsed) return false;
            progress += (elapsed - lastElapsed) * previousRate;
            lastElapsed = elapsed;
            previousRate = speed / interval;
            if (progress + 0.000001f < 1f) return false;
            progress = Math.Max(0f, progress - (float)Math.Floor(progress + 0.000001f));
            return true;
        }
    }
}

namespace SupernaturalExpanded.Journal {
    using global::System;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay;
    using global::System.Collections.Generic;
    using global::System.Reflection;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Skills;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.SimIFace;

internal sealed class SpellResearchSession {
private readonly Sim Actor;
private readonly bool ResearchesEnchantments;
private SkillNames studiedName;
private float appliedRate;
private bool forcedMeter,discovered;
private SpellResearchClock research;
private static readonly MethodInfo ShowMeter=typeof(SkillManager).GetMethod("ShowSkillMeter",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,new Type[]{typeof(Skill),typeof(bool)},null);
private static readonly MethodInfo HideMeter=typeof(SkillManager).GetMethod("HideSkillMeter",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,Type.EmptyTypes,null);
internal bool Discovered {get{return discovered;}}
private string NoEligibleKey {get{return ResearchesEnchantments?"Arcana.EnchantmentResearch.NoEligible":"Arcana.Study.NoEligible";}}
internal static bool HasEligible(Sim actor,bool enchantments){return actor!=null && (enchantments?EnchantmentKnowledge.CanResearch(actor)&&EnchantmentKnowledge.Eligible(actor).Count>0:SpellStudy.TrackFor(actor)!=null&&SpellKnowledge.Eligible(actor).Count>0);}
internal SpellResearchSession(Sim actor,bool enchantments){Actor=actor;ResearchesEnchantments=enchantments;}
internal void Begin(){SpellStudyTrack track=ResearchesEnchantments?new SpellStudyTrack(Sims3.UI.Hud.OccultTypes.Fairy,SkillNames.FairyMagic):SpellStudy.TrackFor(Actor);if(track==null)throw new InvalidOperationException();studiedName=track.Skill;if(track.Occult==Sims3.UI.Hud.OccultTypes.Genie)GenieMagicRegistration.Register();Actor.SkillManager.AddElement(studiedName);BeginStudy();SpellResearchSettings settings=SpellStudy.Settings;research.Start(SpellStudy.Speed(Actor,settings),settings.IntervalMinutes);}
internal void End(){EndStudy();}
internal bool Advance(float elapsed){if(discovered || !HasEligible(Actor,ResearchesEnchantments))return false;StudyLoop(elapsed);return !discovered;}
private bool HasEligibleResearch()
        {
            return ResearchesEnchantments ? EnchantmentKnowledge.Eligible(Actor).Count > 0 : SpellKnowledge.Eligible(Actor).Count > 0;
        }
private void BeginStudy()
        {
            appliedRate = SpellStudy.SkillPointsPerSimMinute(Actor);
            Actor.SkillManager.StartSkillGain(studiedName, appliedRate);
            Skill skill = Actor.SkillManager.GetElement(studiedName);
            if (studiedName == SkillNames.FairyMagic && skill != null && ShowMeter != null && HideMeter != null)
            {
                ShowMeter.Invoke(Actor.SkillManager, new object[] { skill, false });
                forcedMeter = true;
            }
        }
private void EndStudy()
        {
            if (appliedRate <= 0f)
            {
                return;
            }

            float rate = appliedRate;
            appliedRate = 0f;
            bool hide = forcedMeter;
            forcedMeter = false;
            if (Actor != null && Actor.SkillManager != null)
            {
                Actor.SkillManager.StopSkillGain(studiedName, rate);
                if (hide) HideMeter.Invoke(Actor.SkillManager, null);
            }
        }
private void StudyLoop(float elapsed)
        {
            SpellResearchSettings settings = SpellStudy.Settings;
            if (discovered) return;
            if (!HasEligibleResearch())
            {
                SpellKnowledge.Notify(Actor, NoEligibleKey);
                Actor.AddExitReason(ExitReason.Finished);
                return;
            }
            if (!research.Advance(elapsed, SpellStudy.Speed(Actor, settings), settings.IntervalMinutes)) return;
            if (!RandomUtil.RandomChance(settings.DiscoveryChancePercent)) return;
            bool learned;
            if (ResearchesEnchantments)
            {
                List<EnchantmentRecipe> candidates = EnchantmentKnowledge.Eligible(Actor);
                if (candidates.Count == 0) return;
                EnchantmentRecipe recipe = candidates[RandomUtil.GetInt(0, candidates.Count - 1)];
                learned = EnchantmentKnowledge.Learn(Actor, recipe);
            }
            else
            {
                List<SpellEntry> candidates = SpellKnowledge.Eligible(Actor);
                if (candidates.Count == 0) return;
                SpellEntry spell = candidates[RandomUtil.GetInt(0, candidates.Count - 1)];
                learned = SpellKnowledge.Learn(Actor, spell);
            }
            if (!learned)
            {
                SpellKnowledge.Notify(Actor, ResearchesEnchantments ? "Arcana.EnchantmentResearch.CannotSave" : "Arcana.Study.CannotSave");
                Actor.AddExitReason(ExitReason.Finished);
                return;
            }
            discovered = true;
            SpellKnowledge.Notify(Actor, ResearchesEnchantments ? "Arcana.EnchantmentResearch.Discovered" : "Arcana.Study.Discovered", Actor.FullName);
            Actor.AddExitReason(ExitReason.Finished);
        }
}}

namespace SupernaturalExpanded.Journal
{
    using global::System;

    internal static class StudyExperienceRules
    {
        internal const float FallbackPointsPerHour = 6f;

        internal static float PerMinute(float nativePracticePointsPerHour, float practiceMultiplier, float researchFraction)
        {
            if (!Positive(nativePracticePointsPerHour) || !Positive(practiceMultiplier) || !Positive(researchFraction))
                return FallbackPointsPerHour / 60f;
            float rate = nativePracticePointsPerHour / 60f * practiceMultiplier * researchFraction;
            return Positive(rate) ? rate : FallbackPointsPerHour / 60f;
        }

        private static bool Positive(float value) { return value > 0f && !float.IsNaN(value) && !float.IsInfinity(value); }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::System.Reflection;
    using global::Sims3.Gameplay;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Objects.Alchemy;
    using global::Sims3.Gameplay.Skills;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;
    using global::Sims3.UI.Hud;

    internal sealed class SpellStudyTrack
    {
        internal readonly OccultTypes Occult;
        internal readonly SkillNames Skill;

        internal SpellStudyTrack(OccultTypes occult, SkillNames skill)
        {
            Occult = occult;
            Skill = skill;
        }
    }

    internal static class SpellStudy
    {
        internal static SpellResearchSettings Settings
        {
            get { return new SpellResearchSettings(JournalBootstrap.kStudyResearchIntervalMinutes,
                JournalBootstrap.kStudyDiscoveryChancePercent, JournalBootstrap.kStudyExperienceFraction,
                JournalBootstrap.kStudyWitchSpeed, JournalBootstrap.kStudyFairySpeed, JournalBootstrap.kStudyGenieSpeed,
                JournalBootstrap.kStudyWitchMasterBonusPercent, JournalBootstrap.kStudyGenieAscendantBonusPercent,
                JournalBootstrap.kStudyWitchingHourBonusPercent); }
        }

        internal static float Speed(Sim actor, SpellResearchSettings settings)
        {
            return settings.Speed(CastingContext.ReadCapacityRules(actor), SpellResearchSettings.IsWitchingHour(SimClock.Hours24)) *
                GenieBlessings.ResearchFactor(actor);
        }

        internal static string RankUnlockText(string key)
        {
            if (key == "Arcana.Witch.Rank.Unlock.4")
                return JournalText.Format("Arcana.Witch.Rank.Unlock.4", PercentText.Format(Settings.WitchMasterBonusPercent, false));
            if (key == "Arcana.Genie.Rank.Unlock.3")
                return JournalText.Format("Arcana.Genie.Rank.Unlock.3", PercentText.Format(Settings.GenieAscendantBonusPercent, false));
            return JournalText.Get(key);
        }

        internal static float SkillPointsPerSimMinute(Sim actor)
        {
            InteractionObjectPair pair = new InteractionObjectPair((Sims3.Gameplay.Interactions.InteractionDefinition)MagicWand.PracticeSpellCasting.Singleton, actor);
            if (pair.Tuning != null && pair.Tuning.mTradeoff != null)
                foreach (CommodityChange output in pair.Tuning.mTradeoff.mOutputs)
                    if (output.Commodity == CommodityKind.SkillSpellcasting)
                        return StudyExperienceRules.PerMinute(output.mActualValue, CastingRules.PracticeExperience, Settings.ExperienceFraction);
            // Missing or overridden practice tuning must not turn research into a zero-XP interaction.
            return StudyExperienceRules.PerMinute(0f, CastingRules.PracticeExperience, Settings.ExperienceFraction);
        }

        private static readonly SpellStudyTrack[] Tracks =
        {
            new SpellStudyTrack(OccultTypes.Witch, SkillNames.Spellcasting),
            new SpellStudyTrack(OccultTypes.Fairy, SkillNames.FairyMagic),
            new SpellStudyTrack(OccultTypes.Genie, GenieMagicSkill.GenieGuid)
        };

        internal static SpellStudyTrack TrackFor(Sim sim)
        {
            if (sim == null || sim.OccultManager == null)
            {
                return null;
            }

            for (int i = 0; i < Tracks.Length; i++)
            {
                if (sim.OccultManager.HasOccultType(Tracks[i].Occult))
                {
                    return Tracks[i];
                }
            }
            return null;
        }
    }

    internal static class SpellStudyStations
    {
        private static bool active;
        private static AlarmHandle refresh = AlarmHandle.kInvalidHandle;
        internal static void Start()
        {
            if (active) { RefreshAll(); return; }
            active = true;
            World.OnObjectPlacedInLotEventHandler += OnPlaced;
            RefreshAll();
            refresh = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, RefreshAll,
                5f, TimeUnit.Minutes, "Arcana Magic Table interactions", AlarmType.NeverPersisted, null);
        }
        internal static void Stop()
        {
            if (!active) return;
            active = false;
            World.OnObjectPlacedInLotEventHandler -= OnPlaced;
            if (refresh != AlarmHandle.kInvalidHandle) AlarmManager.Global.RemoveAlarm(refresh);
            refresh = AlarmHandle.kInvalidHandle;
        }
        private static void OnPlaced(object sender, EventArgs args)
        {
            // Whole-lot placement can arrive before its embedded objects have been instantiated.
            JournalBootstrap.RunLater(RefreshAll);
        }
        internal static void RefreshAll()
        {
            if (!active) return;
            foreach (AlchemyStation station in Sims3.Gameplay.Queries.GetObjects<AlchemyStation>()) Install(station);
        }
        private static bool Has(AlchemyStation station, Type definition)
        {
            foreach (InteractionObjectPair pair in station.Interactions)
                if (pair.InteractionDefinition != null && pair.InteractionDefinition.GetType() == definition) return true;
            return false;
        }
        private static void Install(AlchemyStation station)
        {
            if (station == null || station.HasBeenDestroyed) return;
            try
            {
                if (!Has(station, OpenGrimoire.Singleton.GetType())) station.AddInteraction(OpenGrimoire.Singleton, true);
                if (!Has(station, StudySpells.Singleton.GetType())) station.AddInteraction(StudySpells.Singleton, true);
                if (!Has(station, ResearchEnchantments.Singleton.GetType())) station.AddInteraction(ResearchEnchantments.Singleton, true);
            }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Adding research to a Magic Table", error); }
        }
    }

    public class StudySpells : Interaction<Sim, AlchemyStation>
    {
        public override ThumbnailKey GetIconKey() { return OccultActionIcons.Thumbnail(Actor); }
        private const uint BenchSlot = 824351309U;
        private const uint PageOffEvent = 101;
        private const uint PageOnEvent = 102;

        private const BindingFlags Methods = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly MethodInfo StartCandles = typeof(AlchemyStation).GetMethod("StartLitCandlesVFX", Methods);
        private static readonly MethodInfo StopCandles = typeof(AlchemyStation).GetMethod("StopLitCandlesVFX", Methods);
        private static readonly MethodInfo Extinguish = typeof(AlchemyStation).GetMethod("FireOneShotCandleExtinguishVFX", Methods);

        public static readonly InteractionDefinition Singleton = new Definition();

        [Persistable(false)]
        private Skill studied;
        [Persistable(false)] private SpellResearchSession session;
        private SkillNames studiedName;
        private bool discovered;

        [Persistable(false)] private GrimoireReadingSession reading;
        [Persistable(false)] private bool readingStarted;

        protected virtual bool OpensGrimoire { get { return false; } }
        protected virtual bool ResearchesEnchantments { get { return false; } }

        private string NoEligibleKey { get { return ResearchesEnchantments ? "Arcana.EnchantmentResearch.NoEligible" : "Arcana.Study.NoEligible"; } }

        private bool HasEligibleResearch()
        {
            return ResearchesEnchantments ? EnchantmentKnowledge.Eligible(Actor).Count > 0 : SpellKnowledge.Eligible(Actor).Count > 0;
        }

        protected override bool Run()
        {
            if (Actor == null || Target == null || Target.HasBeenDestroyed) return false;
            SpellStudyTrack track = ResearchesEnchantments
                ? (EnchantmentKnowledge.CanResearch(Actor) ? new SpellStudyTrack(OccultTypes.Fairy, SkillNames.FairyMagic) : null)
                : SpellStudy.TrackFor(Actor);
            if (track == null)
            {
                return false;
            }

            if (!OpensGrimoire && !HasEligibleResearch())
            {
                SpellKnowledge.Notify(Actor, NoEligibleKey);
                return false;
            }
            if (!OpensGrimoire)
            {
                studiedName = track.Skill;
                if (track.Occult == OccultTypes.Genie) GenieMagicRegistration.Register();
                Actor.SkillManager.AddElement(track.Skill);
                studied = Actor.SkillManager.GetElement(track.Skill);
                if (studied == null) return false;
            }
            if (!Actor.RouteToSlot(Target, (Slot)BenchSlot) || Target.HasBeenDestroyed || !MagicCasters.IsCaster(Actor)) return false;
            if (!OpensGrimoire && !HasEligibleResearch()) { SpellKnowledge.Notify(Actor, NoEligibleKey); return false; }

            StandardEntry();
            try
            {
                AcquireStateMachine("AlchemyStation");
                SetActor("x", Actor);
                SetActor("alchemyStation", Target);
                SetParameter("ProductVersion", ProductVersion.EP7);
                EnterState("x", "EnterAlchemyBench");
                AddPersistentScriptEventHandler(PageOffEvent, HidePage);
                AddPersistentScriptEventHandler(PageOnEvent, ShowPage);
                Candles(StartCandles);
                AnimateSim("ResearchingAlchemy");
                if (OpensGrimoire)
                {
                    reading = new GrimoireReadingSession(Actor);
                    readingStarted = false;
                }
                else BeginStudy();
                bool finished = DoLoop(ExitReason.Default & ~ExitReason.MaxSkillPointsReached, new InsideLoopFunction(StudyLoop), mCurrentStateMachine);
                bool readCompleted = reading != null && reading.ClosedByMenu;
                EndReading();
                EndStudy();
                if (Target != null && !Target.HasBeenDestroyed && Actor != null && !Actor.HasBeenDestroyed)
                    AnimateSim(!OpensGrimoire && discovered ? "DiscoveryNewRecipe" : "ExitResearch");
                Candles(StopCandles);
                Candles(Extinguish);
                return OpensGrimoire ? readCompleted : finished;
            }
            finally
            {
                try { EndReading(); }
                finally { try { EndStudy(); } finally { StandardExit(); } }
            }
        }

        public override void Cleanup()
        {
            try
            {
                try { EndReading(); } finally { EndStudy(); }
                if (Target != null && !Target.HasBeenDestroyed)
                {
                    Candles(StopCandles);
                }
            }
            finally
            {
                base.Cleanup();
            }
        }

        private void Candles(MethodInfo effect)
        {
            if (effect != null && Target != null && !Target.HasBeenDestroyed)
            {
                effect.Invoke(Target, null);
            }
        }

        private void BeginStudy(){ session=new SpellResearchSession(Actor,ResearchesEnchantments);session.Begin(); }

        private void EndStudy(){if(session!=null)session.End();}

        private void EndReading()
        {
            GrimoireReadingSession current = reading;
            reading = null;
            if (current != null) current.Dispose();
        }

        private void StudyLoop(StateMachineClient client, LoopData loop)
        {
            if (reading != null)
            {
                if (Actor == null || Actor.HasBeenDestroyed) return;
                if (!MagicCasters.IsCaster(Actor) || Target == null || Target.HasBeenDestroyed || Actor.HasExitReason(ExitReason.Default & ~ExitReason.MaxSkillPointsReached))
                { Actor.AddExitReason(ExitReason.Finished); return; }
                if (!readingStarted)
                {
                    // The native ResearchingAlchemy entry has completed. Open on its first loop tick,
                    // not while the Sim is routing or before the reading animation has begun.
                    readingStarted = true;
                    GrimoireReadingSession current = reading;
                    current.Closed = delegate
                    {
                        JournalBootstrap.RunLater(delegate
                        {
                            if (reading == current && Actor != null && !Actor.HasBeenDestroyed)
                                Actor.AddExitReason(ExitReason.Finished);
                        });
                    };
                    JournalBootstrap.BeginGrimoireReading(current);
                }
                if (!reading.Active) Actor.AddExitReason(ExitReason.Finished);
                return;
            }
            if (session != null && !session.Advance(loop.mLifeTime))
            { discovered = session.Discovered; Actor.AddExitReason(ExitReason.Finished); }
        }

        private void HidePage(StateMachineClient client, IEvent evt)
        {
            Target.SetGeometryState("pageOff");
        }

        private void ShowPage(StateMachineClient client, IEvent evt)
        {
            Target.SetGeometryState("pageOn");
        }

        public sealed class Definition : InteractionDefinition<Sim, AlchemyStation, StudySpells>, Sims3.Gameplay.Interactions.IHasTraitIcon, Sims3.Gameplay.Interactions.IHasMenuPathIcon
        {

            public Sims3.SimIFace.ResourceKey GetTraitIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }
            public Sims3.SimIFace.ResourceKey GetPathIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }

            protected override string GetInteractionName(Sim actor, AlchemyStation target, InteractionObjectPair pair)
            {
                return JournalText.Get("Arcana.Station.StudySpells");
            }

            protected override bool Test(Sim actor, AlchemyStation target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                if (autonomous || SpellStudy.TrackFor(actor) == null) return false;
                if (SpellKnowledge.Eligible(actor).Count == 0)
                {
                    tooltip = delegate { return JournalText.Get("Arcana.Study.NoEligible"); };
                    return false;
                }
                return true;
            }
        }
    }
}
