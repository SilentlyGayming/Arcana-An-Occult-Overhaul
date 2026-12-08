using System;
using System.Collections.Generic;
using Sims3.SimIFace;

namespace SupernaturalExpanded.Journal
{
    internal sealed class ArcanaSetting
    {
        internal readonly string Key, Category;
        internal readonly bool Default;
        internal ArcanaSetting(string key, bool value) : this(key, "General", value) { }
        internal ArcanaSetting(string key, string category, bool value)
        { Key = key; Category = category; Default = value; }
        internal string Title { get { return JournalText.Get("Arcana.Settings." + Key + ".Title"); } }
        internal string Description { get { return JournalText.Get("Arcana.Settings." + Key + ".Description"); } }
    }

    internal static class ArcanaSettingsCatalog
    {
        internal static readonly ArcanaSetting[] All = {
            new ArcanaSetting("AdultLethalMode", true), new ArcanaSetting("ClassicNames", true),
            new ArcanaSetting("RestrictAlchemy", true)
        };
        internal static readonly string[] Categories = { "General", "Witches", "Genies", "Fairies" };
        internal static ArcanaSetting[] General { get { return InCategory(0); } }
        internal static ArcanaSetting[] InCategory(int index)
        {
            List<ArcanaSetting> settings = new List<ArcanaSetting>();
            if (index >= 0 && index < Categories.Length)
                foreach (ArcanaSetting item in All)
                    if (item.Category == Categories[index]) settings.Add(item);
            return settings.ToArray();
        }
    }

    // Only UI/configuration code reads these values. No gameplay consumer exists yet.
    internal static class ArcanaSettingsStore
    {
        [PersistableStatic] internal static Dictionary<string, bool> sValues;
        [Persistable(false)] private static int generation;
        internal static int Generation { get { return generation; } }
        internal static void EnsureDefaults()
        {
            if (sValues == null) sValues = new Dictionary<string, bool>();
            foreach (ArcanaSetting setting in ArcanaSettingsCatalog.All)
                if (!sValues.ContainsKey(setting.Key)) sValues.Add(setting.Key, setting.Default);
        }
        internal static Dictionary<string, bool> Snapshot()
        { EnsureDefaults(); return new Dictionary<string, bool>(sValues); }
        internal static bool Commit(int session, Dictionary<string, bool> values)
        {
            if (session != generation || values == null) return false;
            EnsureDefaults();
            Dictionary<string, bool> next = new Dictionary<string, bool>(sValues);
            foreach (ArcanaSetting setting in ArcanaSettingsCatalog.All)
            {
                bool value;
                if (values.TryGetValue(setting.Key, out value)) next[setting.Key] = value;
            }
            sValues = next;
            return true;
        }
        // Invalidates UI drafts on every world transition. Persisted values are not
        // cleared at load-start: the game's save deserializer owns that timing.
        internal static void EndSession() { generation++; }
        internal static void ClearAfterQuit() { sValues = null; }
    }

    internal sealed class ArcanaSettingsDraft
    {
        private readonly int generation;
        private readonly Dictionary<string, bool> staged;
        private bool completed;
        internal ArcanaSettingsDraft()
        { generation = ArcanaSettingsStore.Generation; staged = ArcanaSettingsStore.Snapshot(); }
        internal bool Get(ArcanaSetting setting)
        { bool value; return staged.TryGetValue(setting.Key, out value) ? value : setting.Default; }
        internal void Set(ArcanaSetting setting, bool enabled)
        { if (!completed) staged[setting.Key] = enabled; }
        internal void ResetDefaults()
        {
            if (completed) return;
            foreach (ArcanaSetting setting in ArcanaSettingsCatalog.All) staged[setting.Key] = setting.Default;
        }
        internal bool Confirm()
        {
            if (completed) return false;
            completed = true;
            return ArcanaSettingsStore.Commit(generation, staged);
        }
        internal void Cancel() { completed = true; }
    }
}
