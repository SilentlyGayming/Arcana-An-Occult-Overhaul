namespace Arcana
{
    using global::System;
    using global::System.Collections.Generic;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.Careers;
    using global::Sims3.Gameplay.Skills;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;
    using global::Sims3.SimIFace.CAS;
    using global::Sims3.UI.Hud;

    [Persistable]
    public sealed class GenieMagicSkill : Skill
    {
        internal const SkillNames GenieGuid = (SkillNames)0xA9C4B6E2;
        internal const int MaxLevel = 10;
        private float power = float.NaN;
        private bool delicateCasting;
        private long exhaustEnds;
        private long redirectReady;
        private long guaranteeReady;
        private const uint PerksKey = 0xAC530008;
        private const uint PerkHistoryKey = 0xAC530009;
        private List<int> perkData;
        private List<int> perkHistory;
        internal List<int> PerkData { get { return perkData; } set { perkData = value; } }

        public override Skill Clone(SimDescription owner)
        {
            GenieMagicSkill copy = (GenieMagicSkill)base.Clone(owner);
            copy.perkData = PerkSnapshots.Copy(perkData);
            copy.perkHistory = PerkSnapshots.Copy(perkHistory);
            return copy;
        }

        public override void MergeTravelData(Skill skill)
        {
            base.MergeTravelData(skill);
            GenieMagicSkill incoming = skill as GenieMagicSkill;
            if (incoming != null) perkData = PerkSnapshots.Arriving(perkData, incoming.perkData, GenieProgressStore.Ledger,
                ref perkHistory, incoming.perkHistory);
        }

        public GenieMagicSkill() : this(GenieGuid) { }
        public GenieMagicSkill(SkillNames guid) : base(guid) { }

        internal float Capacity
        {
            get { return CasterProfile.Genie.Capacity(CastingRules.RankForSkill(SkillLevel)) * GeniePerks.CapacityFactor(SkillOwner); }
        }

        internal bool DelicateCasting
        {
            get { return delicateCasting; }
            set { delicateCasting = value; }
        }

        internal long ExhaustEnds { get { return exhaustEnds; } set { exhaustEnds = value; } }
        internal long RedirectReady { get { return redirectReady; } set { redirectReady = value; } }
        internal long GuaranteeReady { get { return guaranteeReady; } set { guaranteeReady = value; } }

        internal float Power
        {
            get { return float.IsNaN(power) ? Capacity : Math.Max(0f, Math.Min(Capacity, power)); }
            set { power = Math.Max(0f, Math.Min(Capacity, value)); }
        }

        internal bool IsExhausted { get { return ExhaustEnds > SimClock.CurrentTicks; } }
        internal float RecoveryLimit { get { return GeniePowerPolicy.RecoveryLimit(Capacity, IsExhausted); } }

        internal void ChangePower(float amount)
        {
            if (amount == 0f || float.IsNaN(amount) || float.IsInfinity(amount)) return;
            if (amount > 0f)
            {
                WishRecord fate = WishState.Read(SkillOwner, false);
                if (fate != null && fate.FateSealEnds > SimClock.CurrentTicks) return;
            }
            Power = GeniePowerPolicy.Change(Power, amount, Capacity, IsExhausted);
        }

        public override bool ExportContent(IPropertyStreamWriter writer)
        {
            if (!base.ExportContent(writer)) return false;
            return writer.WriteFloat(0xAC530001, power)
                && writer.WriteBool(0xAC530002, delicateCasting)
                && writer.WriteInt64(0xAC530003, exhaustEnds)
                && writer.WriteInt64(0xAC530006, redirectReady)
                && writer.WriteInt64(0xAC530007, guaranteeReady)
                && PerkSnapshots.Write(writer, PerksKey, perkData)
                && PerkSnapshots.Write(writer, PerkHistoryKey, perkHistory);
        }
        public override bool ImportContent(IPropertyStreamReader reader)
        {
            if (!base.ImportContent(reader)) return false;
            reader.ReadFloat(0xAC530001, out power, float.NaN);
            reader.ReadBool(0xAC530002, out delicateCasting, false);
            reader.ReadInt64(0xAC530003, out exhaustEnds, 0);
            reader.ReadInt64(0xAC530006, out redirectReady, 0);
            reader.ReadInt64(0xAC530007, out guaranteeReady, 0);
            perkData = PerkSnapshots.Read(reader, PerksKey);
            perkHistory = PerkSnapshots.Read(reader, PerkHistoryKey);
            if (float.IsInfinity(power)) power = float.NaN;
            return true;
        }

        internal const string ArtName = "SupernaturalExpanded.LifeStateArt.Genie";

        internal static GenieMagicSkill Prototype()
        {
            Skill casting = SkillManager.GetStaticSkill(SkillNames.Spellcasting);
            if (casting == null || casting.NonPersistableData == null) return null;
            NonPersistableSkillData source = casting.NonPersistableData;
            NonPersistableSkillData data = new NonPersistableSkillData();
            data.Name = "Arcana.Skill.GenieMagic.Name";
            data.Description = "Arcana.Skill.GenieMagic.Description";
            data.Commodity = Sims3.Gameplay.Autonomy.CommodityKind.None;
            data.MaxSkillLevel = MaxLevel;
            data.PointsForNextLevel = source.PointsForNextLevel != null && source.PointsForNextLevel.Length > MaxLevel
                ? (int[])source.PointsForNextLevel.Clone() : new int[] { 0, 100, 300, 600, 1000, 1500, 2100, 2800, 3600, 4500, 5500 };
            data.SkillCategory = source.SkillCategory;
            data.AvailableAgeSpecies = source.AvailableAgeSpecies;
            data.AlwaysDisplayLevelUpTns = source.AlwaysDisplayLevelUpTns;
            ResourceKey icon = new ResourceKey(OccultAssetData.GenieLifeStateArt, 0x2F7D0004, 0);
            data.DreamsAndPromisesIcon = ArtName;
            data.DreamsAndPromisesIconKey = icon;
            data.IconKey = icon;
            data.SkillUIIconKey = icon;
            data.SkillProductVersion = source.SkillProductVersion;
            data.SkillVersion = source.SkillVersion;
            string[] messages = new string[MaxLevel + 1];
            for (int i = 1; i < messages.Length; i++) messages[i] = "Arcana.Skill.GenieMagic.LevelUp";
            data.LevelUpStrings = messages;
            GenieMagicSkill skill = new GenieMagicSkill();
            skill.mNonPersistableData = data;
            return skill;
        }
    }

    internal static class GeniePower
    {
        internal const float RegenerationPerHour = 10f;

        internal static GenieMagicSkill Read(SimDescription sim, bool create)
        {
            if (sim == null || sim.SkillManager == null) return null;
            GenieMagicSkill skill = sim.SkillManager.GetElement(GenieMagicSkill.GenieGuid) as GenieMagicSkill;
            if (skill == null && create)
            {
                GenieMagicRegistration.Register();
                sim.SkillManager.AddElement(GenieMagicSkill.GenieGuid);
                skill = sim.SkillManager.GetElement(GenieMagicSkill.GenieGuid) as GenieMagicSkill;
            }
            return skill;
        }

        internal static float Get(SimDescription sim)
        {
            GenieMagicSkill skill = Read(sim, false);
            return skill == null ? CapacityOf(sim) : skill.Power;
        }

        internal static float CapacityOf(SimDescription sim)
        {
            GenieMagicSkill skill = Read(sim, false);
            return skill == null ? CasterProfile.Genie.Capacity(Rank.Novice) : skill.Capacity;
        }

        internal static float Change(SimDescription sim, float amount)
        {
            GenieMagicSkill skill = Read(sim, true);
            if (skill == null || amount == 0f) return 0f;
            float before = skill.Power;
            skill.ChangePower(amount);
            float delta = skill.Power - before;
            if (delta != 0f) JournalBootstrap.RefreshMeter();
            return delta;
        }

        internal static void RegenerateAll(float minutes, Sim[] sims)
        {
            bool changed = false;
            GenieRain.Tick();
            foreach (Sim sim in sims)
            {
                if (sim == null || sim.HasBeenDestroyed || sim.SimDescription == null || sim.SimDescription.IsDead) continue;
                CasterKind kind;
                if (!MagicCasters.TryKind(sim, out kind) || kind != CasterKind.Genie) continue;
                try
                {
                    RefillNativePoints(sim);
                    GenieMagicSkill skill = Read(sim.SimDescription, false);
                    if (skill == null) continue;
                    float before = skill.Power;
                    if (before >= skill.RecoveryLimit) continue;
                    skill.ChangePower(RegenerationPerHour * Recovery(sim).Rate * minutes / 60f);
                    if (skill.Power != before) changed = true;
                }
                catch (ResetException) { throw; }
                catch (Exception error) { JournalBootstrap.Report("Genie power upkeep", error); }
            }
            if (changed) JournalBootstrap.RefreshMeter();
        }

        internal static PowerRecovery Recovery(Sim sim)
        {
            CastingRules rules = MagicCasters.ReadRules(sim);
            return Recovery(sim, ref rules);
        }

        internal static PowerRecovery Recovery(Sim sim, ref CastingRules rules)
        {
            bool fizzled = sim.BuffManager != null && sim.BuffManager.HasElement(MagicRecovery.FizzleBuff);
            rules.InLamp = LampRetreat.IsResting(sim);
            WishRecord fate = WishState.Read(sim.SimDescription, false);
            rules.FateSealed = fate != null && fate.FateSealEnds > SimClock.CurrentTicks;
            return rules.RegenerationFactors(sim.IsSleeping || rules.InLamp, false, fizzled);
        }

        internal static void RefillNativePoints(Sim sim)
        {
            OccultGenie genie = sim == null || sim.OccultManager == null ? null : sim.OccultManager.GetOccultType(OccultTypes.Genie) as OccultGenie;
            OccultMagicPointSystem points = genie == null ? null : genie.MagicPoints;
            if (points == null || sim.BuffManager == null) return;
            points.RestorePoints();
        }
    }

    internal static class GeniePowerPolicy
    {
        internal static float RecoveryLimit(float capacity, bool exhausted)
        { return InnatePowerMath.RecoveryLimit(capacity, exhausted); }

        // Recovery never lowers power already held above the exhaustion ceiling.
        internal static float Change(float power, float amount, float capacity, bool exhausted)
        {
            if (amount <= 0f) return InnatePowerMath.Loss(power, amount, 0f);
            return InnatePowerMath.Gain(power, amount, capacity, exhausted);
        }
    }

    internal static class WishRules
    {
        internal const int Fortune = CastingRules.WishFortune;
        internal const float CheatDeathInitialChance = 90f;
        internal const float CareerPenalty = 20f;

        internal static int RepossessionCredit(int debtBefore, int debtAfter, int value)
        {
            int deducted = Math.Min(debtBefore, Math.Max(0, value));
            return debtAfter == debtBefore - deducted ? deducted : 0;
        }

        internal static float DeathChance(int escapes)
        { return Math.Max(0f, CheatDeathInitialChance - 10f * Math.Max(0, escapes)); }

        internal static int MoreWishesDelta(bool success, bool extra)
        { return success ? (extra ? 1 : 0) : -1; }

        internal const float GuaranteeHours = 7f * 24f;
        internal const float MaximumAccuracy = 95f;
        internal const float RomanceMinLiking = -100f;

        internal static bool GuaranteeAvailable(float power, bool ownsPerk, long ready, long now)
        { return ownsPerk && power > 0f && ready <= now; }

        internal static bool OrdinaryAvailable(float power, float capacity, bool exhausted)
        { return !exhausted && capacity > 0f && power >= capacity; }

        internal static float Cost(WishMode mode, float power, float capacity)
        {
            if (mode == WishMode.Lamp) return 0f;
            return mode == WishMode.Guaranteed ? power : capacity;
        }

        internal static float PlayerAccuracy(float accuracy, bool genieLaw)
        { return Math.Max(0f, Math.Min(MaximumAccuracy, accuracy + (genieLaw ? CastingRules.GenieLawWishBonus : 0f))); }

        internal static float NpcAccuracy(float liking, int mood)
        {
            int moodBonus = mood < -50 ? -10 : mood < -10 ? -5 : mood < 10 ? 0 : mood < 75 ? 5 : 10;
            float relationship = 0.2f * Math.Max(-100f, Math.Min(100f, liking));
            return Math.Max(40f, Math.Min(MaximumAccuracy, 70f + relationship + moodBonus));
        }

        internal static bool Concealed(WishKind kind)
        { return kind == WishKind.Love || kind == WishKind.Happiness || kind == WishKind.CheatDeath; }

        internal static bool RequiredSuccess(WishMode mode)
        { return mode == WishMode.Own || mode == WishMode.Guaranteed; }

        internal static bool IsMenuMode(WishMode mode)
        { return mode == WishMode.Other || mode == WishMode.Own || mode == WishMode.Lamp; }

        internal static WishMode ResolveMode(WishMode mode, float power, bool ownsPerk, long ready, long now)
        { return mode == WishMode.Other && GuaranteeAvailable(power, ownsPerk, ready, now) ? WishMode.Guaranteed : mode; }

        internal static bool OrdinarySucceeds(float accuracy, float roll)
        { return roll < accuracy; }

        internal static string FailureKey(WishKind kind, bool scandal)
        {
            switch (kind)
            {
                case WishKind.WorldPeace: return "Arcana.Genie.Wish.Failure.World";
                case WishKind.Resurrect: return "Arcana.Genie.Wish.Failure.Resurrect";
                case WishKind.MoreWishes: return "Arcana.Genie.Wish.Failure.More";
                case WishKind.LongLife: return "Arcana.Genie.Wish.Failure.LongLife";
                case WishKind.LargeFamily: return "Arcana.Genie.Wish.Failure.Family";
                case WishKind.Fortune: return "Arcana.Genie.Wish.Failure.Fortune";
                case WishKind.Beauty: return "Arcana.Genie.Wish.Failure.Beauty";
                case WishKind.FreeGenie: return "Arcana.Genie.Wish.Failure.Freedom";
                case WishKind.Youth: return "Arcana.Genie.Wish.Failure.Youth";
                case WishKind.Fame: return scandal ? "Arcana.Genie.Wish.Failure.Scandal" : "Arcana.Genie.Wish.Failure.Fame";
                default: return null;
            }
        }

        internal static bool CanReceive(bool dead, bool playableGhost, bool beingReaped)
        { return (!dead || playableGhost) && !beingReaped; }

        internal static bool CanOffer(WishDefinition wish, bool installed, bool lamp)
        { return wish != null && installed && (!wish.LampOnly || lamp); }

        internal static float NormalizedPerformance(float performance, bool xpBased)
        { return xpBased ? performance * 100f : performance; }

        internal static bool CanGainFame(uint level, bool installed, bool enabled)
        { return installed && enabled && level < 4; }
    }

    [Persistable]
    public sealed class WishEffectSkill : Skill
    {
        internal const SkillNames WishGuid = (SkillNames)0xA9C4B6E3;
        private const int StreamVersion = 6;
        private WishRecord record = new WishRecord();
        private bool restoreTravelBuffs;
        private float wrongMinutes, beautyMinutes, loveMinutes, joyMinutes;
        private int wrongMood;
        private ulong loveTargetId;

        internal void RestoreTravelBuffs(Sims3.Gameplay.Actors.Sim sim)
        {
            if (!restoreTravelBuffs) return;
            WishBuffs.RestoreTravel(sim, wrongMinutes, wrongMood, beautyMinutes, loveMinutes, loveTargetId, joyMinutes);
            restoreTravelBuffs = false;
        }

        internal WishRecord Record { get { if (record == null) record = new WishRecord(); return record; } }
        public WishEffectSkill() : this(WishGuid) { }
        public WishEffectSkill(SkillNames guid) : base(guid) { }
        internal static WishEffectSkill Prototype()
        {
            WishEffectSkill skill = new WishEffectSkill();
            NonPersistableSkillData data = new NonPersistableSkillData();
            data.Name = "Arcana.Genie.WishRecord"; data.Description = "Arcana.Genie.WishRecord";
            data.MaxSkillLevel = 1; data.PointsForNextLevel = new int[] { int.MaxValue };
            data.SkillCategory = SkillCategory.Hidden; data.SkillProductVersion = ProductVersion.EP6;
            data.AvailableAgeSpecies = CASAGSAvailabilityFlags.HumanAgeMask;
            skill.mNonPersistableData = data;
            return skill;
        }
        public override Skill Clone(SimDescription owner)
        {
            WishEffectSkill copy = (WishEffectSkill)base.Clone(owner);
            copy.record = Record.Clone(); return copy;
        }
        public override void OnSkillAddition(bool suppressTNS) { }
        public override bool OnLoadFixup() { SkillGainRate = 0f; return base.OnLoadFixup(); }
        public override bool ExportContent(IPropertyStreamWriter writer)
        {
            if (!base.ExportContent(writer)) return false;
            Sims3.Gameplay.Actors.Sim sim = SkillOwner == null ? null : SkillOwner.CreatedSim;
            if (sim != null && sim.BuffManager != null)
                WishBuffs.CaptureTravel(sim, out wrongMinutes, out wrongMood, out beautyMinutes, out loveMinutes, out loveTargetId, out joyMinutes);
            WishRecord value = Record;
            return writer.WriteInt64(0xAC520003, value.JoyEnds)
                && writer.WriteInt64(0xAC520004, value.SadEnds)
                && writer.WriteBool(0xAC520005, value.CareerPending)
                && writer.WriteUint64(0xAC520006, (ulong)value.CareerGuid)
                && writer.WriteInt64(0xAC520007, value.CareerExpires)
                && writer.WriteBool(0xAC520008, value.WorkStarted)
                && writer.WriteBool(0xAC520009, value.WaitForCurrentShift)
                && writer.WriteFloat(0xAC52000A, value.PenaltyRemaining)
                && writer.WriteFloat(0xAC52000B, value.LastPerformance)
                && writer.WriteInt32(0xAC52000C, value.LastCareerLevel)
                && writer.WriteFloat(0xAC520020, wrongMinutes)
                && writer.WriteInt32(0xAC520021, wrongMood)
                && writer.WriteFloat(0xAC520022, beautyMinutes)
                && writer.WriteFloat(0xAC520023, loveMinutes)
                && writer.WriteUint64(0xAC520024, loveTargetId)
                && writer.WriteFloat(0xAC520025, joyMinutes)
                && writer.WriteInt32(0xAC520026, StreamVersion)
                && writer.WriteInt64(0xAC520027, value.LoveRevealAt)
                && writer.WriteBool(0xAC520028, value.ConcealedJoy)
                && writer.WriteUint64(0xAC520029, value.TemporaryLoveTarget)
                && writer.WriteBool(0xAC52002A, value.TemporaryLoveHadNativeFlag)
                && writer.WriteInt64(0xAC52002B, value.WorldEnds)
                && writer.WriteInt32(0xAC52002C, value.WorldKind)
                && writer.WriteBool(0xAC52002D, value.WorldOwnsTrait)
                && writer.WriteInt64(0xAC52002F, value.FateSealEnds)
                && writer.WriteBool(0xAC520031, value.YouthPending)
                && writer.WriteUint64(0xAC520032, value.YouthViewer)
                && WriteBlessings(writer, value);
        }

        private static bool WriteBlessings(IPropertyStreamWriter writer, WishRecord value)
        {
            long[] ends = value.Blessings();
            for (uint index = 0; index < ends.Length; index++)
                if (!writer.WriteInt64(0xAC520036 + index, ends[index])) return false;
            return writer.WriteInt32(0xAC52003C, value.Desire)
                && writer.WriteUint64(0xAC52003D, value.DesireGenie)
                && writer.WriteInt64(0xAC52003E, value.DesireAsked)
                && writer.WriteBool(0xAC52003F, value.DesireOpen)
                && writer.WriteFloat(0xAC520040, value.AthleticBonus)
                && writer.WriteBool(0xAC520041, value.InLamp)
                && writer.WriteInt64(0xAC520042, value.BlessingCooldownEnds)
                && writer.WriteBool(0xAC520043, value.DeathProtection)
                && writer.WriteInt32(0xAC520044, value.DeathEscapes)
                && writer.WriteBool(0xAC520045, value.DeathProtectionAttempted);
        }
        public override bool ImportContent(IPropertyStreamReader reader)
        {
            if (!base.ImportContent(reader)) return false;
            record = new WishRecord();
            reader.ReadInt64(0xAC520003, out record.JoyEnds, 0);
            reader.ReadInt64(0xAC520004, out record.SadEnds, 0);
            reader.ReadBool(0xAC520005, out record.CareerPending, false);
            ulong career; reader.ReadUint64(0xAC520006, out career, 0); record.CareerGuid = (OccupationNames)career;
            reader.ReadInt64(0xAC520007, out record.CareerExpires, 0);
            reader.ReadBool(0xAC520008, out record.WorkStarted, false);
            reader.ReadBool(0xAC520009, out record.WaitForCurrentShift, false);
            reader.ReadFloat(0xAC52000A, out record.PenaltyRemaining, 0f);
            reader.ReadFloat(0xAC52000B, out record.LastPerformance, 0f);
            reader.ReadInt32(0xAC52000C, out record.LastCareerLevel, 0);
            reader.ReadFloat(0xAC520020, out wrongMinutes, 0f);
            reader.ReadInt32(0xAC520021, out wrongMood, -25);
            reader.ReadFloat(0xAC520022, out beautyMinutes, 0f);
            reader.ReadFloat(0xAC520023, out loveMinutes, 0f);
            reader.ReadUint64(0xAC520024, out loveTargetId, 0);
            reader.ReadFloat(0xAC520025, out joyMinutes, 0f);
            int version;
            reader.ReadInt32(0xAC520026, out version, 0);
            if (version >= 1)
            {
                reader.ReadInt64(0xAC520027, out record.LoveRevealAt, 0);
                reader.ReadBool(0xAC520028, out record.ConcealedJoy, false);
            }
            if (version >= 2)
            {
                reader.ReadUint64(0xAC520029, out record.TemporaryLoveTarget, 0);
                reader.ReadBool(0xAC52002A, out record.TemporaryLoveHadNativeFlag, false);
                reader.ReadInt64(0xAC52002B, out record.WorldEnds, 0);
                reader.ReadInt32(0xAC52002C, out record.WorldKind, 0);
                reader.ReadBool(0xAC52002D, out record.WorldOwnsTrait, false);
                reader.ReadInt64(0xAC52002F, out record.FateSealEnds, 0);
                reader.ReadBool(0xAC520031, out record.YouthPending, false);
                reader.ReadUint64(0xAC520032, out record.YouthViewer, 0);
            }
            if (version >= 4)
            {
                long[] ends = record.Blessings();
                for (uint index = 0; index < ends.Length; index++) reader.ReadInt64(0xAC520036 + index, out ends[index], 0);
                reader.ReadInt32(0xAC52003C, out record.Desire, 0);
                reader.ReadUint64(0xAC52003D, out record.DesireGenie, 0);
                reader.ReadInt64(0xAC52003E, out record.DesireAsked, 0);
                reader.ReadBool(0xAC52003F, out record.DesireOpen, false);
                reader.ReadFloat(0xAC520040, out record.AthleticBonus, 0f);
                reader.ReadBool(0xAC520041, out record.InLamp, false);
            }
            if (version >= 5) reader.ReadInt64(0xAC520042, out record.BlessingCooldownEnds, 0);
            // Legacy 0xAC520001, 0xAC520002 and 0xAC52000D stay unread; only grants made by this version travel.
            if (version >= 6)
            {
                reader.ReadBool(0xAC520043, out record.DeathProtection, false);
                reader.ReadInt32(0xAC520044, out record.DeathEscapes, 0);
                reader.ReadBool(0xAC520045, out record.DeathProtectionAttempted, record.DeathProtection);
                record.DeathEscapes = Math.Max(0, record.DeathEscapes);
            }
            restoreTravelBuffs = wrongMinutes > 0f || loveMinutes > 0f || joyMinutes > 0f;
            SkillGainRate = 0f; return true;
        }
    }

    [Persistable]
    internal sealed class WishRecord
    {
        internal long JoyEnds;
        internal long SadEnds;
        internal long LoveRevealAt;
        internal bool ConcealedJoy;
        internal ulong TemporaryLoveTarget;
        internal bool TemporaryLoveHadNativeFlag;
        internal long WorldEnds;
        internal int WorldKind;
        internal bool WorldOwnsTrait;
        internal long FateSealEnds;
        internal bool YouthPending;
        internal ulong YouthViewer;
        internal bool CareerPending;
        internal OccupationNames CareerGuid;
        internal long CareerExpires;
        internal bool WorkStarted;
        internal bool WaitForCurrentShift;
        internal float PenaltyRemaining;
        internal float LastPerformance;
        internal int LastCareerLevel;
        internal long[] BlessingEnds = new long[BlessingRules.Count];
        internal int Desire;
        internal ulong DesireGenie;
        internal long DesireAsked;
        internal bool DesireOpen;
        internal float AthleticBonus;
        internal bool InLamp;
        internal bool AdviceLent;
        internal long BlessingCooldownEnds;
        internal bool DeathProtection;
        internal bool DeathProtectionAttempted;
        internal int DeathEscapes;
        internal void ScheduleLoveReveal(long when)
        {
            if (LoveRevealAt == 0 || when < LoveRevealAt) LoveRevealAt = when;
        }

        internal bool TakeLoveReveal(long now)
        {
            if (LoveRevealAt <= 0 || LoveRevealAt > now) return false;
            LoveRevealAt = 0;
            return true;
        }

        internal bool TakeJoyEnd(long now)
        {
            if (JoyEnds <= 0 || JoyEnds > now) return false;
            JoyEnds = 0;
            return true;
        }

        internal WishRecord Clone()
        {
            WishRecord copy = (WishRecord)MemberwiseClone();
            copy.BlessingEnds = (long[])Blessings().Clone();
            copy.AdviceLent = false;
            return copy;
        }

        internal long[] Blessings()
        {
            if (BlessingEnds == null || BlessingEnds.Length != BlessingRules.Count)
            {
                long[] ends = new long[BlessingRules.Count];
                if (BlessingEnds != null) Array.Copy(BlessingEnds, ends, Math.Min(BlessingEnds.Length, ends.Length));
                BlessingEnds = ends;
            }
            return BlessingEnds;
        }
    }

    internal sealed class GenieProfile : CasterProfile
    {
        internal const float FirstRankCapacity = 100f;
        internal const float CapacityPerRank = 50f;
        internal const float BorrowedSpellCost = 1.25f;
        internal const float AccuracyPerRank = 2f;
        private static readonly float[] Rebound = { 0f, 5f, 10f, 15f, 20f };
        private static readonly float[] Floor = { 5f, 8f, 12f, 16f, 20f };

        internal override float InnateSpellCost { get { return BorrowedSpellCost; } }
        internal override bool Backlash { get { return true; } }
        internal override float Capacity(Rank rank) { return FirstRankCapacity + CapacityPerRank * (int)rank; }
        internal override float RankAccuracy(Rank rank) { return AccuracyPerRank * (int)rank; }

        internal override float ReboundChance(int tier)
        {
            return tier >= 0 && tier < Rebound.Length ? Rebound[tier] : 0f;
        }

        internal override float BacklashFloor(int tier)
        {
            return tier >= 0 && tier < Floor.Length ? Floor[tier] : 0f;
        }
    }
}
