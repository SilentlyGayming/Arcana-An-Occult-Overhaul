namespace Arcana
{
    using global::System;
    using global::System.Text;
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.Gameplay.Actors;

    // Receives Arcana's gameplay records. Only the optional developer package installs one.
    public interface IArcanaRecorder
    {
        bool Wants(string category);
        void Record(string category, string name, long correlation, string detail);
    }

    public interface ILinkRecorder
    {
        void Charm(ulong id, ulong item, ulong creator, Sim owner, string state);
        void Link(Sim actor, Sim partner, bool carries, bool eligible);
    }

    public static class ArcanaEvents
    {
        private static IArcanaRecorder recorder;
        private static long next;

        public static IArcanaRecorder Recorder
        {
            get { return recorder; }
            set { recorder = value; }
        }

        internal static bool On { get { return recorder != null; } }

        internal static bool Wants(string category)
        {
            IArcanaRecorder current = recorder;
            if (current == null) return false;
            try { return current.Wants(category); }
            catch (Exception) { return false; }
        }

        internal static void Charm(EnchantmentRecord record, Sim owner, string state)
        {
            ILinkRecorder links = recorder as ILinkRecorder;
            if (links == null) return;
            try { links.Charm(record.Id, record.ObjectId, record.Creator, owner, state); }
            catch (Exception) { }
        }

        internal static void Link(Sim actor, Sim partner, bool carries)
        {
            ILinkRecorder links = recorder as ILinkRecorder;
            if (links == null) return;
            try { links.Link(actor, partner, carries, carries && (partner != null || SharedPower.Eligible(actor))); }
            catch (Exception) { }
        }

        internal static long NewId() { return ++next; }

        internal static void Write(string category, string name, long correlation, params object[] pairs)
        {
            IArcanaRecorder current = recorder;
            if (current == null) return;
            try
            {
                if (!current.Wants(category)) return;
                StringBuilder text = new StringBuilder();
                for (int i = 0; i + 1 < pairs.Length; i += 2)
                {
                    if (text.Length > 0) text.Append(' ');
                    text.Append(pairs[i]).Append('=').Append(Value(pairs[i + 1]));
                }
                current.Record(category, name, correlation, text.ToString());
            }
            catch (Exception)
            {
                // A faulty recorder must never interrupt gameplay.
            }
        }

        internal static string Who(Sim sim)
        {
            if (sim == null || sim.SimDescription == null) return "none";
            return sim.SimDescription.FullName + "#" + sim.SimDescription.SimDescriptionId.ToString("x");
        }

        internal static string What(GameObject obj)
        {
            if (obj == null) return "none";
            return obj.GetType().Name + "#" + obj.ObjectId.Value.ToString("x");
        }

        private static string Value(object value)
        {
            if (value == null) return "null";
            if (value is float) return ((float)value).ToString("0.###", global::System.Globalization.CultureInfo.InvariantCulture);
            string text = value.ToString();
            return text.IndexOf(' ') >= 0 ? "\"" + text + "\"" : text;
        }
    }
}
