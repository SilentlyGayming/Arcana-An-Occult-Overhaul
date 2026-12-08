using System;
using System.Collections.Generic;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.CustomContent;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace SupernaturalExpanded.Journal
{
    // One custom moodlet an occult registers. The ID is supplied by the occult, because
    // each occult hashes its own prefix and saved moodlets depend on those IDs.
    internal sealed class OccultMoodlet
    {
        internal readonly string Name;
        internal readonly BuffNames Id;
        internal readonly int Mood;
        internal readonly float Hours;
        internal readonly string Icon;
        internal readonly BuffNames[] Donors;

        internal OccultMoodlet(string name, BuffNames id, int mood, float hours, string icon, BuffNames[] donors)
        { Name = name; Id = id; Mood = mood; Hours = hours; Icon = icon; Donors = donors; }
    }

    // Builds and registers custom moodlets the way the native buff list defines them.
    internal static class OccultMoodlets
    {
        internal const float Indefinite = -1f / 60f;

        internal static Buff.BuffData Data(BuffNames guid, string name, string description, int mood, float hours, bool romance)
        {
            Buff.BuffData data = new Buff.BuffData();
            data.mBuffGuid = guid; data.mBuffName = name; data.mDescription = description; data.mHelpText = "";
            data.mEffectValue = mood; data.mTimeoutSimMinutes = hours * 60f;
            data.mAxisEffected = mood == 0 ? MoodAxis.None : mood < 0 ? MoodAxis.Uncomfortable : MoodAxis.Happy;
            data.mPolarityOverride = mood < 0 ? Polarity.Negative : mood > 0 ? Polarity.Positive : Polarity.Neutral;
            data.mAvailabilityFlags = CASAGSAvailabilityFlags.HumanAgeMask;
            data.mIncreasedEffectivenessList = new List<SocialManager.SocialEffectiveness>();
            data.mReducedEffectivenessList = new List<SocialManager.SocialEffectiveness>();
            if (romance) data.mReducedEffectivenessList.Add(SocialManager.SocialEffectiveness.Romance);
            data.mDisallowedOccults = new List<OccultTypes>(); data.mNeededTraitList = new List<TraitNames>();
            data.mFacialIdles = new string[0]; data.mVersion = 1.0; data.mProductVersion = ProductVersion.EP6;
            data.mBuffCategory = BuffCategory.Mental;
            UseIcon(data, mood < 0 ? BuffNames.FeelingUnlucky : BuffNames.WishForLove);
            return data;
        }

        // The moodlet's own data: name and description keys, then its icon (donor art or Arcana art).
        internal static Buff.BuffData Data(OccultMoodlet moodlet, string key)
        {
            Buff.BuffData data = Data(moodlet.Id, key + ".Name", key + ".Description", moodlet.Mood, moodlet.Hours, false);
            foreach (BuffNames donor in moodlet.Donors)
                if (UseIcon(data, donor)) break;
            if (moodlet.Icon != null)
            {
                string icon = "SupernaturalExpanded.GenieIcon." + moodlet.Icon;
                data.mThumbKey = new ResourceKey(ResourceUtils.HashString64(icon), 0x2F7D0004, 0);
                data.mThumbString = icon;
            }
            return data;
        }

        internal static bool UseIcon(Buff.BuffData data, BuffNames donor)
        {
            BuffInstance icon;
            if (!BuffManager.BuffDictionary.TryGetValue((ulong)donor, out icon)) return false;
            data.mThumbKey = icon.ThumbKey;
            data.mThumbString = icon.ThumbString;
            return true;
        }

        internal static void Add(BuffNames id, Buff buff, string enumName)
        {
            BuffManager.BuffDictionary.Add((ulong)id, buff.CreateBuffInstance());
            BuffManager.sBuffEnumValues.AddNewEnumValue(enumName, id);
        }

        internal static OccultMoodlet Find(OccultMoodlet[] all, string name)
        {
            foreach (OccultMoodlet moodlet in all) if (moodlet.Name == name) return moodlet;
            return null;
        }
    }
}
