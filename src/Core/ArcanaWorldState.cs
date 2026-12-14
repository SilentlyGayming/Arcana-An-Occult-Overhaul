namespace Arcana
{
    using global::System;
    using global::System.Collections.Generic;
    using global::Sims3.SimIFace;

    // Track collection identity across world changes without keeping the previous world's objects
    // alive.
    internal static class WorldStateOwnership
    {
        [Persistable(false)] private static readonly Dictionary<string, WeakReference> owned = new Dictionary<string, WeakReference>();
        [Persistable(false)] private static bool active;

        internal static T Own<T>(string key, T value) where T : class
        {
            if (active) Remember(key, value);
            return value;
        }

        private static void Remember(string key, object value)
        {
            if (value == null) owned.Remove(key);
            else owned[key] = new WeakReference(value);
        }

        internal static void Reconcile<T>(string key, ref T value, bool transitioning) where T : class
        {
            WeakReference previous;
            if (transitioning && value != null && owned.TryGetValue(key, out previous)
                && object.ReferenceEquals(previous.Target, value)) value = null;
            // A newly deserialized field, even from an untagged legacy save, is retained.
            Remember(key, value);
        }

        internal static void Activate() { active = true; }
        internal static void Suspend() { active = false; }
        internal static void Clear() { active = false; owned.Clear(); }
    }
}
