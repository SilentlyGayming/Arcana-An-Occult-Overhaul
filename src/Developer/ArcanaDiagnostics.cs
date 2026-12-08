namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::System.Text;
    using global::Sims3.SimIFace;
    using global::Sims3.UI;

    // TEMPORARY runtime diagnostics for the Grimoire's JAZZ machine (0.9.10.6). Enabled with the GrimoireAnimLog
    // console cheat; entering it again shows the log and turns it off. Every built Grimoire clip carries script
    // events on its first and last frame (Sim clip 0x7400 + 2k, book clip 0x7500 + 2k, k = Actions index, +1 for
    // the last frame), so the log shows which clips really play, for which actor, in which order and when they
    // finish. Clips without these events (a stale or conflicting package) never appear in the log at all.
    internal static class GrimoireDiagnostics
    {
        internal const string Command = "GrimoireAnimLog";
        internal const uint SimBase = 0x7400, BookBase = 0x7500;
        // Same order as assets/Animations/Grimoire/manifest.json (clip order).
        internal static readonly string[] Actions = { "examine", "study_start", "study_loop01", "study_loop01b",
            "study_loop01c", "study_loop02", "study_loop02b", "study_loop02c", "study_return02a", "study_return02b",
            "study_stop", "study_read" };
        [Persistable(false)] private static bool enabled;
        [Persistable(false)] private static readonly List<string> lines = new List<string>();
        [Persistable(false)] private static int origin;
        private static readonly CommandHandler Handler = new CommandHandler(Execute);
        [Persistable(false)] private static bool registered;

        internal static bool Enabled { get { return enabled; } }

        internal static void Register()
        {
            ArcanaCheats.Register(Command, JournalText.Get("Arcana.Cheat.GrimoireLog.Help"), Handler, ref registered);
        }

        internal static void Stop()
        {
            if (registered && CommandSystem.Exists()) CommandSystem.UnregisterCommand(Command);
            registered = false;
            enabled = false;
            lines.Clear();
        }

        private static int Execute(object[] arguments)
        {
            if (!enabled)
            {
                lines.Clear();
                origin = System.Environment.TickCount;
                enabled = true;
                SimpleMessageDialog.Show(JournalText.Get("Arcana.Cheat.GrimoireLog.Title"), JournalText.Get("Arcana.Cheat.GrimoireLog.On"));
                return 1;
            }
            enabled = false;
            StringBuilder text = new StringBuilder();
            int first = Math.Max(0, lines.Count - 60);
            for (int i = first; i < lines.Count; i++) text.AppendLine(lines[i]);
            SimpleMessageDialog.Show(JournalText.Get("Arcana.Cheat.GrimoireLog.Title"),
                lines.Count == 0 ? JournalText.Get("Arcana.Cheat.GrimoireLog.Empty") : text.ToString());
            return 1;
        }

        internal static void Log(string what)
        {
            if (!enabled) return;
            lines.Add(string.Format("{0,7:0.00}s {1}", (System.Environment.TickCount - origin) / 1000f, what));
            if (lines.Count > 400) lines.RemoveRange(0, 100);
        }

        // A plain list: the game's CLR v2 mscorlib lacks the member the compiler needs for iterator (yield) methods.
        internal static List<uint> EventIds()
        {
            List<uint> ids = new List<uint>(4 * Actions.Length);
            for (uint k = 0; k < Actions.Length; k++)
            {
                ids.Add(SimBase + 2 * k); ids.Add(SimBase + 2 * k + 1);
                ids.Add(BookBase + 2 * k); ids.Add(BookBase + 2 * k + 1);
            }
            return ids;
        }

        internal static void OnClipEvent(StateMachineClient client, IEvent evt)
        {
            if (!enabled || evt == null) return;
            uint id = evt.EventId;
            bool book = id >= BookBase;
            uint k = (id - (book ? BookBase : SimBase)) / 2;
            string action = k < Actions.Length ? Actions[k] : "?";
            Log(string.Format("{0} {1} {2}", book ? "book" : "sim ", action, (id & 1) == 0 ? "start" : "end"));
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Text;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.Gameplay.Core;

    // One buffered diagnostic per attempt, never a notification or recurring task.
    internal sealed class EnchantTrace
    {
        private static int attempts, loadAttempts;
        internal static void OnWorldLoaded() { loadAttempts = 0; }
        private readonly StringBuilder lines = new StringBuilder();
        private readonly int started = System.Environment.TickCount;
        private bool finished;
        internal static EnchantTrace Begin(Sim actor, GameObject target)
        {
            int number = ++attempts;
            int inLoad = ++loadAttempts;
            if (!Cheats.sTestingCheatsEnabled) return null;
            EnchantTrace trace = new EnchantTrace();
            trace.Note("attempt=" + number + " firstSessionInvocation=" + (number == 1) + " firstAfterLoad=" + (inLoad == 1));
            trace.State("begin", actor, target);
            return trace;
        }
        internal void Note(string text) { lines.Append(unchecked(System.Environment.TickCount - started)).Append("ms ").AppendLine(text); }
        internal void State(string stage, Sim actor, GameObject target)
        {
            // Diagnostics must never change cleanup or reset behavior.
            try
            {
            if (actor == null || target == null || actor.HasBeenDestroyed || target.HasBeenDestroyed) { Note(stage + " unavailable actor/target"); return; }
            Note(stage + " type=" + target.GetType().FullName + " id=" + target.ObjectId.Value + " position=" + target.Position
                + " inventory=" + target.InInventory + " world=" + target.InWorld + " uses=" + target.UseCount
                + " posture=" + (actor.Posture == null ? "null" : actor.Posture.GetType().FullName)
                + " carryGraph=" + (actor.CarryStateMachine != null) + " occupiedHand=" + (actor.GetObjectInRightHand() != null)
                + " exitReasons=" + actor.ExitReason
                + " exitDefault=" + actor.HasExitReason(ExitReason.Default) + " userCancel=" + actor.HasExitReason(ExitReason.UserCanceled));
            }
            catch (Exception error) { Note(stage + " diagnostic state unavailable: " + error.GetType().FullName); }
        }
        internal void Finish(Sim actor, GameObject target)
        {
            if (finished) return;
            finished = true;
            State("finish", actor, target);
            string text = lines.ToString().Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
            JournalBootstrap.WriteLog("<EnchantingDiagnostics>" + text + "</EnchantingDiagnostics>");
        }
    }
}
