namespace Arcana
{
    using global::System;
    using global::System.Globalization;
    using global::System.Text;
    using global::Sims3.SimIFace;

    internal static class JournalText
    {
        private const string MissingKey = "Arcana.Common.TextUnavailable";

        internal static string Get(string key)
        {
            string text = StringTable.GetLocalizedString(ResourceUtils.HashString64(key));
            if (!string.IsNullOrEmpty(text) && text.Trim().Length != 0)
            {
                return text;
            }
            return English(key);
        }

        internal static string English(string key)
        {
            return ArcanaEnglish.Lookup(key) ?? ArcanaEnglish.Lookup(MissingKey);
        }

        internal static string Format(string key, params object[] values)
        {
            try
            {
                return string.Format(CultureInfo.CurrentCulture, Get(key), values);
            }
            catch (FormatException)
            {
                return string.Format(CultureInfo.CurrentCulture, English(key), values);
            }
        }
    }

    internal static class NativeText
    {
        internal static string Normalize(string value)
        {
            StringBuilder result = new StringBuilder();
            if (value != null)
                foreach (char character in value)
                    if (char.IsLetterOrDigit(character)) result.Append(char.ToLowerInvariant(character));
            return result.ToString();
        }
    }

    internal static class PerkText
    {
        internal static string[] Entry(string treePrefix, string key, int tiers)
        {
            string prefix = treePrefix + key;
            string[] entry = new string[tiers + 1];
            entry[0] = JournalText.Get(prefix + ".Tagline");
            for (int tier = 1; tier <= tiers; tier++)
            {
                entry[tier] = JournalText.Get(prefix + ".Description." + tier.ToString(CultureInfo.InvariantCulture));
            }
            return entry;
        }
    }

    internal static class PercentText
    {
        internal static long AbsoluteTenths(double percent)
        {
            return (long)Math.Floor(Math.Abs(percent) * 10.0 + 0.5);
        }

        internal static string Format(float percent, bool signed)
        {
            if (float.IsNaN(percent) || float.IsInfinity(percent))
            {
                return JournalText.Get("Arcana.Common.UnavailableValue");
            }

            long tenths = AbsoluteTenths(percent);
            string number = (tenths / 10m).ToString("0.#", CultureInfo.CurrentCulture);

            if (signed)
            {
                return JournalText.Format("Arcana.Common.SignedPercent", percent < 0f && tenths != 0 ? "-" : "+", number);
            }
            return JournalText.Format("Arcana.Common.Percent", number);
        }
    }
}
