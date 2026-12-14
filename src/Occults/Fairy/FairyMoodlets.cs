namespace Arcana
{
    using global::System;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.SimIFace;

    internal static class ElfshotIllness
    {
        internal const float Hours = 6f;
        internal const float DrainPerHour = 10f;
        internal static readonly BuffNames Id = FairyMoodlets.Id("Elfshot");
        private static readonly CommodityKind[] Needs = { CommodityKind.Hunger, CommodityKind.Bladder,
            CommodityKind.Energy, CommodityKind.Hygiene, CommodityKind.Fun };
        internal static bool ValidTarget(Sim actor, Sim target)
        { return actor != target && FairyPowerGate.Human(target) && target.SimDescription.ChildOrAbove
            && !target.SimDescription.IsDead && target.InWorld && target.Motives != null; }
        // Native buff timeout persists the illness across save/load. Never replay missed
        // time or drive a need below neutral: this curse itself cannot cause starvation.
        internal static float Drain(float value, float minutes)
        { return Math.Min(Math.Max(value, 0f), DrainPerHour * Math.Max(0f, Math.Min(5f, minutes)) / 60f); }
        internal static void Upkeep(Sim[] sims, float minutes)
        {
            foreach (Sim sim in sims)
            {
                if (sim == null || sim.HasBeenDestroyed || sim.Motives == null || sim.BuffManager == null
                    || !sim.BuffManager.HasElement(Id) || sim.SimDescription == null || sim.SimDescription.IsDead) continue;
                foreach (CommodityKind kind in Needs)
                {
                    Motive motive = sim.Motives.GetMotive(kind);
                    if (motive == null) continue;
                    float amount = Drain(sim.Motives.GetValue(kind), minutes);
                    if (amount > 0f) sim.Motives.ChangeValue(kind, -amount);
                }
            }
        }
    }

    // Consume precisely the moodlet previewed by a picker, never a replacement with the same ID.
    internal static class MoodletAbsorption
    {
        // Use actual native timers, not UITimeoutCount: the HUD can estimate a
        // countdown for an endless motive/status buff. No list of moodlet IDs.
        internal static bool Eligible(Sim owner, BuffInstance buff)
        {
            if (owner == null || owner.HasBeenDestroyed || owner.BuffManager == null || buff == null || buff.mBuff == null) return false;
            if (buff.UIBuffPolarity != 0 || buff.EffectValue <= 0f || buff.PermaMoodlet || buff.mTimeoutPaused) return false;
            // These are source CATEGORIES, not a good/bad moodlet catalog.
            // A status/proximity source can renew a finite timer indefinitely.
            if (buff.BuffOrigin == Origin.FromPregnancy || buff.BuffOrigin == Origin.FromAttractiveCompany) return false;
            if (!FiniteTimer(buff.TimeoutCount)) return false;
            // Need-driven effects and buffs actively supplied by objects must
            // not be eaten while their source would immediately replace them.
            if (buff.mBuff.SolveCommodity != Sims3.Gameplay.Autonomy.CommodityKind.None) return false;
            foreach (BuffManager.BuffSourceInfo source in owner.BuffManager.GetBuffSourceList((BuffNames)buff.BuffGuid))
                if (source != null && (source.InInventory || !FiniteTimer(source.Timeleft))) return false;
            return true;
        }

        private static bool FiniteTimer(float minutes)
        { return minutes > 0f && minutes < float.MaxValue && !float.IsNaN(minutes) && !float.IsInfinity(minutes); }

        internal static bool Consume(Sim target, BuffInstance expected, float effect)
        {
            if (!Eligible(target, expected)) return false;
            if (!Object.ReferenceEquals(target.BuffManager.GetElement(expected.BuffGuid), expected) || expected.EffectValue != effect) return false;
            target.BuffManager.RemoveElement(expected.BuffGuid);
            return !target.BuffManager.HasElement(expected.BuffGuid);
        }
    }

    // Match the native HUD's localization parameters, using the moodlet's OWNER
    // rather than the selected caster (the picker also supports other Sims).
    internal static class MoodletText
    {
        internal static string Name(Sim owner, BuffInstance buff)
        {
            return Sims3.Gameplay.UI.Responder.Instance.LocalizationModel.LocalizeString(owner.IsFemale,
                buff.mBuffName, new object[] { owner, buff.BuffNameParameter3 });
        }
        internal static string Description(Sim owner, BuffInstance buff)
        {
            bool[] genders = buff.TargetSim == null ? new bool[] { owner.IsFemale }
                : new bool[] { owner.IsFemale, buff.TargetSim.IsFemale };
            return Sims3.Gameplay.UI.Responder.Instance.LocalizationModel.LocalizeString(genders,
                buff.InstanceDescription, new object[] { owner, buff.TargetSim, buff.DescriptionParameter3 });
        }
    }

    internal static class FairyMoodlets
    {
        private const float Indefinite = OccultMoodlets.Indefinite;

        private static OccultMoodlet Moodlet(string name, int mood, float hours, params BuffNames[] donors)
        { return new OccultMoodlet(name, Id(name), mood, hours, null, donors); }

        internal static readonly OccultMoodlet[] All =
        {
            Moodlet("EmotionallyDrained", -15, Indefinite, BuffNames.Tired),
            Moodlet("FadingSpirit", -30, Indefinite, BuffNames.Tired),
            Moodlet("FadingAway", -60, Indefinite, BuffNames.Tired),
            Moodlet("Exhaustion", 0, CastingRules.ExhaustionDays * 24f, BuffNames.Tired),
            Moodlet("Elfshot", -15, 6f, BuffNames.Nauseous),
            Moodlet("WorldUndone", 0, 72f, BuffNames.FeelingLucky),
            Moodlet("BottledDelight", 20, 12f, BuffNames.WishHappiness),
            Moodlet("BottledGloom", -20, 12f, BuffNames.FeelingUnlucky),
            Moodlet("ProjectedDelight", 15, 6f, BuffNames.WishHappiness),
            Moodlet("ProjectedGloom", -15, 6f, BuffNames.FeelingUnlucky),
            Moodlet("LastingJoy", 40, Indefinite, BuffNames.WishHappiness),
            Moodlet("LastingSorrow", -40, Indefinite, BuffNames.FeelingUnlucky),
            Moodlet("EnchantedDelight", 20, Indefinite, BuffNames.WishHappiness),
            Moodlet("EnchantedGloom", -20, Indefinite, BuffNames.FeelingUnlucky),
            Moodlet("EnchantedLuck", 10, Indefinite, BuffNames.FeelingLucky),
            Moodlet("EnchantedGuest", 10, Indefinite, BuffNames.NewFriend),
            Moodlet("EnchantedTemper", -10, Indefinite, BuffNames.Awkward),
            Moodlet("EnchantedDaywalker", 0, Indefinite, BuffNames.Sparkly),
            Moodlet("EnchantedGhostGlamour", 0, Indefinite),
            Moodlet("EnchantedMoonbound", 0, Indefinite, BuffNames.Werewolf),
            Moodlet("EnchantedTogether", 0, Indefinite, BuffNames.AmongFriends, BuffNames.NewFriend),
            Moodlet("EnchantedHomeward", 0, Indefinite),
            Moodlet("EnchantedTidebound", 0, Indefinite),
            Moodlet("EnchantedSecondChance", 0, Indefinite),
            Moodlet("EnchantedHexProof", 0, Indefinite),
            Moodlet("EnchantedVigor", 0, Indefinite),
            Moodlet("EnchantedWard", 0, Indefinite),
            Moodlet("EnchantedMisfortune", 0, Indefinite),
            Moodlet("EnchantedBane", -20, Indefinite, BuffNames.DepletedMagic, BuffNames.FeelingUnlucky),
            Moodlet("ClownObject", -10, Indefinite, BuffNames.ItsJustSoTragic, BuffNames.FeelingUnlucky),
            Moodlet("ClownNearby", -20, Indefinite, BuffNames.HeartBroken, BuffNames.FeelingUnlucky),
            Moodlet("ClownMisery", -50, Indefinite, BuffNames.TragicClown, BuffNames.HeartBroken),
        };

        internal static readonly BuffNames EmotionallyDrained = Id("EmotionallyDrained");
        internal static readonly BuffNames FadingSpirit = Id("FadingSpirit");
        internal static readonly BuffNames FadingAway = Id("FadingAway");
        internal static readonly BuffNames Exhaustion = Id("Exhaustion");
        internal static readonly BuffNames[] Depletion = { EmotionallyDrained, FadingSpirit, FadingAway };

        internal static BuffNames Id(string name)
        { return (BuffNames)ResourceUtils.HashString64("ArcanaFairy:" + name); }

        internal static OccultMoodlet Find(string name) { return OccultMoodlets.Find(All, name); }

        internal static void Register()
        {
            foreach (OccultMoodlet moodlet in All)
            {
                if (moodlet.Name == "EnchantedLuck")
                {
                    RegisterLuckIcon(moodlet);
                    continue;
                }
                if (BuffManager.BuffDictionary.ContainsKey((ulong)moodlet.Id)) continue;
                string key = "Arcana.Fairy.Moodlet." + moodlet.Name;
                Buff.BuffData data = OccultMoodlets.Data(moodlet, key);
                data.mProductVersion = ProductVersion.EP7;
                if (moodlet.Name == "ClownObject" || moodlet.Name == "ClownNearby")
                {
                    string icon = "Arcana.Moodlet." + moodlet.Name;
                    ResourceKey image = ResourceKey.CreatePNGKey(icon, 0u);
                    if (World.ResourceExists(image)) { data.mThumbKey = image; data.mThumbString = icon; }
                }
                if (moodlet.Name == "EnchantedGhostGlamour" || moodlet.Name == "EnchantedMoonbound")
                {
                    string icon = "SupernaturalExpanded.HudIcon." + (moodlet.Name == "EnchantedGhostGlamour" ? "Ghost" : "Werewolf");
                    ResourceKey image = ResourceKey.CreatePNGKey(icon, 0u);
                    if (World.ResourceExists(image)) { data.mThumbKey = image; data.mThumbString = icon; }
                }
                if (moodlet.Name.StartsWith("Enchanted", StringComparison.Ordinal))
                {
                    string icon = "Arcana.Moodlet." + moodlet.Name;
                    ResourceKey image = ResourceKey.CreatePNGKey(icon, 0u);
                    if (World.ResourceExists(image)) { data.mThumbKey = image; data.mThumbString = icon; }
                }
                if (moodlet.Name == "ClownMisery")
                    data.mFacialIdles = new string[] { "FacialSad" };
                OccultMoodlets.Add(moodlet.Id, moodlet.Name == "EnchantedDaywalker" ? (Buff)new BuffEnchantedDaywalker(data) : new Buff(data), key + ".Name");
            }
        }

        private static void RegisterLuckIcon(OccultMoodlet moodlet)
        {
            BuffInstance native;
            if (!BuffManager.BuffDictionary.TryGetValue((ulong)BuffNames.FeelingLucky, out native) || native == null) return;
            BuffInstance current;
            if (BuffManager.BuffDictionary.TryGetValue((ulong)moodlet.Id, out current) && current != null
                && current.ThumbKey.Equals(native.ThumbKey) && current.ThumbString == native.ThumbString) return;
            string key = "Arcana.Fairy.Moodlet." + moodlet.Name;
            Buff.BuffData data = OccultMoodlets.Data(moodlet, key);
            data.mProductVersion = ProductVersion.EP7;
            data.mThumbKey = native.ThumbKey;
            data.mThumbString = native.ThumbString;
            if (current == null) OccultMoodlets.Add(moodlet.Id, new Buff(data), key + ".Name");
            else BuffManager.BuffDictionary[(ulong)moodlet.Id] = new Buff(data).CreateBuffInstance();
        }

        internal static bool NeedsUpdatedIcon(BuffNames id, BuffInstance instance)
        {
            BuffInstance template;
            return instance != null && BuffManager.BuffDictionary.TryGetValue((ulong)id, out template)
                && template != null && (!instance.ThumbKey.Equals(template.ThumbKey) || instance.ThumbString != template.ThumbString);
        }

        internal static bool NeedsLuckIcon(BuffInstance instance)
        {
            BuffInstance native;
            return instance != null && BuffManager.BuffDictionary.TryGetValue((ulong)BuffNames.FeelingLucky, out native)
                && native != null && (!instance.ThumbKey.Equals(native.ThumbKey) || instance.ThumbString != native.ThumbString);
        }

        internal static bool Give(Sim sim, BuffNames id, float minutes)
        {
            if (sim == null || sim.BuffManager == null) return false;
            if (id == Id("EnchantedLuck")) RegisterLuckIcon(Find("EnchantedLuck"));
            BuffInstance template;
            if (!BuffManager.BuffDictionary.TryGetValue((ulong)id, out template)) return false;
            sim.BuffManager.RemoveElement(id);
            return sim.BuffManager.AddElementIgnoreDelay(id, template.EffectValue, minutes, Source(id));
        }

        internal static bool Give(Sim sim, string name, float strength)
        {
            OccultMoodlet moodlet = Find(name);
            if (moodlet == null || sim == null || sim.BuffManager == null) return false;
            sim.BuffManager.RemoveElement(moodlet.Id);
            int mood = (int)Math.Round(moodlet.Mood * Math.Max(0f, strength));
            return sim.BuffManager.AddElementIgnoreDelay(moodlet.Id, mood, moodlet.Hours * 60f, Source(moodlet.Id));
        }

        // Enchantment descriptions carry their own localized source line. Origin.None
        // prevents the native HUD from also appending its generic From Fairy label.
        internal static Origin Source(BuffNames id)
        {
            return id == Id("EnchantedDelight") || id == Id("EnchantedGloom") || id == Id("EnchantedLuck")
                || id == Id("EnchantedGuest") || id == Id("EnchantedTemper") || id == Id("EnchantedDaywalker")
                || id == Id("EnchantedGhostGlamour") || id == Id("EnchantedMoonbound") || id == Id("EnchantedTogether") || id == Id("EnchantedBane")
                || id == Id("EnchantedHomeward") || id == Id("EnchantedTidebound") || id == Id("EnchantedSecondChance")
                || id == Id("EnchantedHexProof") || id == Id("EnchantedVigor") || id == Id("EnchantedWard") || id == Id("EnchantedMisfortune")
                || id == Id("ClownObject") || id == Id("ClownNearby") || id == Id("ClownMisery") ? Origin.None : Origin.FromFairy;
        }

        internal static void UpdateDepletion(Sim sim, CastingRules rules, float power)
        {
            if (sim.BuffManager == null) return;
            BuffNames wanted = BuffNames.Undefined;
            if (rules.Fairy.Feeling && power <= 0f)
                wanted = power > -25f ? EmotionallyDrained : power > -50f ? FadingSpirit : FadingAway;
            foreach (BuffNames depletion in Depletion)
                if (depletion != wanted && sim.BuffManager.HasElement(depletion)) sim.BuffManager.RemoveElement(depletion);
            if (wanted != BuffNames.Undefined && !sim.BuffManager.HasElement(wanted)) Give(sim, wanted, -1f);
        }
    }
}
