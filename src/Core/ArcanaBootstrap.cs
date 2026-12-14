using Sims3.SimIFace;
using System.Reflection;

[assembly: Tunable]
[assembly: PersistableStatic]
[assembly: AssemblyVersion("0.9.0.0")]
[assembly: AssemblyFileVersion("0.9.11.4")]

namespace Arcana
{
    using global::System;
    using global::System.Collections.Generic;
    using global::Sims3.UI.Hud;

    public static partial class JournalBootstrap
    {
        [Tunable]
        public static bool kInstantiator = false;

        [Tunable] public static float kStudyExperienceFraction = 0.40f;
        [Tunable] public static float kStudyResearchIntervalMinutes = 30f;
        [Tunable] public static float kStudyDiscoveryChancePercent = 25f;
        [Tunable] public static float kStudyWitchSpeed = 1f;
        [Tunable] public static float kStudyFairySpeed = 0.5f;
        [Tunable] public static float kStudyGenieSpeed = 0.5f;
        [Tunable] public static float kStudyWitchMasterBonusPercent = 10f;
        [Tunable] public static float kStudyGenieAscendantBonusPercent = 25f;
        [Tunable] public static float kStudyWitchingHourBonusPercent = 20f;

        private static SimologyEntry entry;
        private static OccultMeter meter;
        private static JournalWindow window;
        private static bool worldReady;
        internal static bool IsWorldReady { get { return worldReady; } }
        private static int generation;
        [Persistable(false)] private static string loadedWorld;
        [Persistable(false)] private static bool loadPending;
        private static readonly Dictionary<string, bool> reportedOperations = new Dictionary<string, bool>();

        static JournalBootstrap()
        {
            DeathManagement.Install();
            AccuracySources.Register(OccultTypes.Witch, CasterAttributes.ReadAccuracy);
            AttributeSources.Register(OccultTypes.Witch, JournalText.Get("Arcana.Journal.Overview.Attributes.PowerRegeneration"),
                CasterAttributes.ReadRegeneration);
            AttributeSources.Register(OccultTypes.Witch, JournalText.Get("Arcana.Journal.Overview.Attributes.SpellCost"),
                CasterAttributes.ReadSpellCost);
            foreach (OccultTypes innate in new OccultTypes[] { OccultTypes.Fairy, OccultTypes.Genie })
            {
                AccuracySources.Register(innate, CasterAttributes.ReadAccuracy);
                AttributeSources.Register(innate, JournalText.Get("Arcana.Journal.Overview.Attributes.PowerRegeneration"),
                    CasterAttributes.ReadInnateRegeneration);
                AttributeSources.Register(innate, JournalText.Get("Arcana.Journal.Overview.Attributes.SpellCost"), CasterAttributes.ReadSpellCost);
            }
            AttributeSources.Register(OccultTypes.Genie, JournalText.Get("Arcana.Journal.Overview.Attributes.BacklashChance"),
                CasterAttributes.ReadBacklash);
            World.OnWorldLoadFinishedEventHandler += OnWorldLoaded;
            World.OnWorldLoadStartedEventHandler += OnWorldStarting;
            World.OnWorldQuitEventHandler += OnWorldQuit;
        }

        private static void OnWorldStarting(object sender, EventArgs args)
        {
            loadPending = true;
            WorldStateOwnership.Suspend();
            EnchantedGrove.ForgetAll();
            OnWorldExiting(sender, args);
            reportedOperations.Clear();
            foreach (PerkProgressSource source in PerkProgressSource.All) source.ResetThresholds();
            try
            {
                WishState.Prepare();
                if (GameUtils.IsInstalled(ProductVersion.EP7)) SpellKnowledgeGates.Prepare();
                MagicLifecycle.Prepare();
            }
            catch (ResetException)
            {
                throw;
            }
            catch (Exception error)
            {
                Report("Preparing Spell Knowledge and Witch recovery", error);
            }
        }

        private static void OnWorldLoaded(object sender, EventArgs args)
        {
            string currentWorld = World.GetWorldFileName();
            bool transitioning = loadPending || (loadedWorld != null && !string.Equals(loadedWorld, currentWorld, StringComparison.OrdinalIgnoreCase));
            WorldStateOwnership.Suspend();
            if (transitioning) EnchantedGrove.ForgetAll();
            OnWorldExiting(sender, args);
            // A restored collection has a different managed identity from the previous
            // world's live collection. A missing static field may retain that identity.
            ReconcileWorldState(transitioning);
            loadedWorld = currentWorld;
            loadPending = false;
            worldReady = true;
            DeathManagement.Start();
            if (GameUtils.IsInstalled(ProductVersion.EP7))
            {
                try { PerkLedger.StartWorld(); }
                catch (ResetException) { throw; }
                catch (Exception error) { Report("Preparing travelling perk ledgers", error); }
            }
            FairyHooks.HideObsoleteFairyReward();
            RunLater(FairyHooks.HideObsoleteFairyReward);
            ArcanaCheats.Start();
            try { ArcanaSettingsAccess.Start(); }
            catch (ResetException) { ArcanaSettingsAccess.Stop(); throw; }
            catch (Exception error) { ArcanaSettingsAccess.Stop(); Report("Starting Arcana settings", error); }
            try { OccultPieMenu.Start(); }
            catch (Exception error) { ReportOnce("Starting occult menu icons", error); }
            try { WishState.Start(); }
            catch (ResetException) { throw; }
            catch (Exception error) { Report("Starting Genie wishes", error); }
            entry = new SimologyEntry();
            entry.Refresh();
            meter = new OccultMeter();
            try
            {
                MagicLifecycle.Start();
            }
            catch (ResetException)
            {
                throw;
            }
            catch (Exception error)
            {
                MagicLifecycle.Stop();
                Report("Starting Witch gameplay", error);
            }
            meter.RefreshNow();
            meter.Refresh();
        }

        private static void OnWorldQuit(object sender, EventArgs args)
        {
            WorldStateOwnership.Suspend();
            EnchantedGrove.ForgetAll();
            try { OnWorldExiting(sender, args); }
            finally
            {
                WorldStateOwnership.Clear();
                loadedWorld = null;
                loadPending = false;
                ArcanaSettingsStore.ClearAfterQuit();
                StatusReaders.ClearIcons();
                MagicCasters.GeneratedHands = null;
                HeartsDesireLedger.Clear();
                RisingTide.Clear();
                GeniePerks.Clear();
                WitchProgressStore.sRecords = null;
                GenieProgressStore.sRecords = null;
                FairyProgressStore.sRecords = null;
                FairyEnchantments.Clear();
                EnchantmentEffects.ClearSaved();
                EnchantmentNative.ClearSaved();
                SupernaturalVisitors.ClearSaved();
                EnchantmentRuntime.Clear();
                FairyMenu.Clear();
                FairyTuning.Clear();
                GenieRain.ResetSaved();
                WishLamp.ResetSaved();
                WishRepossession.ResetSaved();
                SpellKnowledgeGates.Restore();
                SpellKnowledgeRegistration.Restore();
                GenieWishMenu.Restore();
                DeathManagement.ClearSaved();
            }
        }

        private static void ReconcileWorldState(bool transitioning)
        {
            MagicCasters.ReconcileWorld(transitioning);
            WorldStateOwnership.Reconcile("witchPerks", ref WitchProgressStore.sRecords, transitioning);
            WorldStateOwnership.Reconcile("geniePerks", ref GenieProgressStore.sRecords, transitioning);
            WorldStateOwnership.Reconcile("fairyPerks", ref FairyProgressStore.sRecords, transitioning);
            FairyEnchantments.ReconcileWorld(transitioning);
            EnchantmentEffects.ReconcileWorld(transitioning);
            EnchantmentNative.ReconcileWorld(transitioning);
            SupernaturalVisitors.ReconcileWorld(transitioning);
            GeniePerks.ReconcileWorld(transitioning);
            RisingTide.ReconcileWorld(transitioning);
            HeartsDesireLedger.ReconcileWorld(transitioning);
            WorldStateOwnership.Reconcile("rain", ref GenieRain.sRain, transitioning);
            WorldStateOwnership.Reconcile("lamp", ref WishLamp.sHandoffs, transitioning);
            WorldStateOwnership.Reconcile("repo", ref WishRepossession.sRequests, transitioning);
            WorldStateOwnership.Reconcile("settings", ref ArcanaSettingsStore.sValues, transitioning);
            DeathManagement.ReconcileWorld(transitioning);
            WorldStateOwnership.Activate();
        }

        private static void OnWorldExiting(object sender, EventArgs args)
        {
            worldReady = false;
            PerkLedger.WorldReady = false;
            generation++;
            DeathManagement.Stop();
            ArcanaSettingsAccess.Stop();
            ArcanaCheats.Stop();
            SupernaturalVisitors.Suspend();
            OccultPieMenu.Stop();
            LampRetreat.ReleaseAll();
            WishAging.Clear();
            WishState.Stop();
            MagicLifecycle.Stop();
            UiAnimationClock.Shutdown();
            Close(window);
            if (meter != null)
            {
                OccultMeter oldMeter = meter;
                meter = null;
                oldMeter.Dispose();
            }
            if (entry != null)
            {
                SimologyEntry old = entry;
                entry = null;
                try
                {
                    old.Dispose();
                }
                catch (Exception error)
                {
                    Report("Removing the Simology button", error);
                }
            }
        }

        internal static void RunLater(Sims3.UI.Function action)
        {
            if (!worldReady)
            {
                return;
            }
            int token = generation;
            Simulator.AddObject(new Sims3.UI.OneShotFunctionTask(delegate
            {
                if (worldReady && token == generation)
                {
                    try { action(); }
                    catch (ResetException) { throw; }
                    catch (Exception error)
                    {
                        if (!ArcanaEvents.On) return;
                        MethodInfo method = action.Method;
                        string owner = method.DeclaringType == null ? "unknown" : method.DeclaringType.FullName;
                        ReportOnce("Deferred callback: " + owner + "." + method.Name, error);
                    }
                }
            }));
        }

        internal static void TryRun(string operation, Sims3.UI.Function action)
        {
            try { action(); }
            catch (ResetException) { throw; }
            catch (Exception error) { ReportOnce(operation, error); }
        }

        // Routine failures go only to an active recorder.
        internal static void ReportOnce(string operation, Exception error)
        {
            if (!ArcanaEvents.On || reportedOperations.ContainsKey(operation)) return;
            reportedOperations[operation] = true;
            ArcanaEvents.Write("error", "report", 0L, "operation", operation, "error", error.GetType().Name, "message", error.Message);
        }

        internal static void Report(string operation, Exception error)
        {
            if (reportedOperations.ContainsKey(operation)) return;
            if (ArcanaEvents.On) ReportOnce(operation, error);
            else reportedOperations[operation] = true;
            WriteLog("<Operation>" + Escape(operation) + "</Operation><Exception>"
                + Escape(error.ToString()) + "</Exception>");
        }

        private static bool WriteLog(string payload)
        {
            try
            {
                uint handle = 0;
                Simulator.CreateScriptErrorFile(ref handle);
                if (handle == 0)
                {
                    return false;
                }
                try
                {
                    string xml = "<SupernaturalJournal>" + payload + "</SupernaturalJournal>";
                    char[] buffer = new char[xml.Length + 1];
                    xml.CopyTo(0, buffer, 0, xml.Length);
                    return Simulator.AppendToScriptErrorFile(handle, buffer);
                }
                finally
                {
                    Simulator.CloseScriptErrorFile(handle);
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static string Escape(string value)
        {
            return value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
        }
    }
}
