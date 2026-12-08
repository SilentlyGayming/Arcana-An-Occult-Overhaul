namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.Skills;
    using global::Sims3.UI.Hud;

    internal struct RankState
    {
        internal readonly int Rank;
        internal readonly float Progress;
        internal readonly int Reached;

        internal RankState(int rank, float progress, int reached)
        {
            Rank = rank;
            Progress = progress;
            Reached = reached;
        }
    }

    internal static class PerkProgression
    {
        internal const int RankCount = 5;
        internal const int MilestoneCount = 13;
        internal const int AllMask = (1 << MilestoneCount) - 1;
        private const int StepsPerRank = 3;
        private const long Milli = 1000L;

        private static readonly int[] points = { 1, 1, 2, 2, 3, 3, 3, 3, 3, 4, 4, 5, 6 };

        internal static readonly int[] WitchRankStarts = { 0, 3, 6, 8, 10 };
        internal static readonly int[] GenieRankStarts = { 0, 2, 4, 6, 8 };

        internal static int PointsFor(int milestone)
        {
            return points[milestone];
        }

        internal static int PointsIn(int mask)
        {
            int total = 0;
            for (int i = 0; i < MilestoneCount; i++)
            {
                if ((mask & (1 << i)) != 0)
                {
                    total += points[i];
                }
            }
            return total;
        }

        private static int HighestClaimed(int mask)
        {
            for (int i = MilestoneCount - 1; i >= 0; i--)
            {
                if ((mask & (1 << i)) != 0)
                {
                    return i;
                }
            }
            return -1;
        }

        internal static long ToThousandths(float skillPoints)
        {
            if (float.IsNaN(skillPoints) || skillPoints <= 0f)
            {
                return 0L;
            }
            double scaled = Math.Floor((double)skillPoints * 1000.0);
            return scaled > 1e15 ? 1000000000000000L : (long)scaled;
        }

        internal static long ExperienceForSkill(float skillPoints, int level, int[] pointsForNextLevel)
        {
            long experience = ToThousandths(skillPoints);
            if (pointsForNextLevel == null || level <= 0 || level > pointsForNextLevel.Length)
            {
                return experience;
            }
            return Math.Max(experience, (long)pointsForNextLevel[level - 1] * Milli);
        }

        internal static long[] RankThresholds(int[] pointsForNextLevel, int maxLevel, int[] rankStartLevels)
        {
            if (pointsForNextLevel == null || maxLevel <= 0)
            {
                return null;
            }

            long[] thresholds = new long[RankCount];
            long previous = 0L;
            for (int rank = 0; rank < RankCount; rank++)
            {
                int level = (rankStartLevels[rank] * maxLevel + 5) / 10;
                long xp = 0L;
                if (level > 0)
                {
                    if (level > pointsForNextLevel.Length)
                    {
                        return null;
                    }
                    xp = (long)pointsForNextLevel[level - 1] * Milli;
                }
                if (xp < previous)
                {
                    xp = previous;
                }
                thresholds[rank] = xp;
                previous = xp;
            }
            return thresholds;
        }

        private static bool IsReached(int milestone, long xpMilli, long[] thresholds)
        {
            if (milestone == 0)
            {
                return true;
            }
            if (thresholds == null)
            {
                return false;
            }

            int rank = milestone / StepsPerRank;
            int step = milestone % StepsPerRank;
            long low = thresholds[rank];
            if (step == 0)
            {
                return xpMilli >= low;
            }
            long span = thresholds[rank + 1] - low;
            return 3L * (xpMilli - low) >= step * span;
        }

        internal static int Reached(long xpMilli, long[] thresholds)
        {
            int count = 0;
            while (count < MilestoneCount && IsReached(count, xpMilli, thresholds))
            {
                count++;
            }
            return count;
        }

        internal static RankState GetRankState(long xpMilli, long[] thresholds, int claimedMask)
        {
            int reached = Reached(xpMilli, thresholds);
            int floor = HighestClaimed(claimedMask) + 1;
            int count = Math.Max(reached, floor);
            int index = count - 1;
            int rank = Math.Min(index / StepsPerRank, RankCount - 1);
            if (rank >= RankCount - 1)
            {
                return new RankState(rank, 1f, count);
            }

            int step = index % StepsPerRank;
            float lower = step / 3f;
            float progress = lower;
            if (thresholds != null && reached >= floor)
            {
                long low = thresholds[rank];
                long span = thresholds[rank + 1] - low;
                if (span > 0L)
                {
                    progress = (float)(xpMilli - low) / span;
                }
            }
            return new RankState(rank, Math.Max(lower, Math.Min((step + 1) / 3f, progress)), count);
        }
    }

    internal abstract class PerkProgressSource
    {
        internal const long NoExperience = -1L;

        internal static readonly PerkProgressSource Witch = new WitchPerkProgress();
        internal static readonly PerkProgressSource Genie = new GeniePerkProgress();
        internal static readonly PerkProgressSource Fairy = new FairyPerkProgress();
        internal static readonly PerkProgressSource[] All = { Witch, Genie, Fairy };

        private readonly SkillNames skillName;
        private readonly int[] rankStarts;
        private readonly PerkLedger ledger;
        private long[] thresholds;
        internal void ResetThresholds() { thresholds = null; }

        protected PerkProgressSource(SkillNames skillName, int[] rankStarts, PerkLedger ledger)
        {
            this.skillName = skillName;
            this.rankStarts = rankStarts;
            this.ledger = ledger;
        }

        internal abstract OccultTree Tree { get; }

        internal static PerkProgressSource For(OccultTypes primary)
        {
            switch (primary)
            {
                case OccultTypes.Witch: return Witch;
                case OccultTypes.Genie: return Genie;
                case OccultTypes.Fairy: return Fairy;
                default: return null;
            }
        }

        private int displayedRevision=-1;
        internal PowerProgress Read(SimIdentity identity)
        {
            return Read(identity, null);
        }

        internal PowerProgress Read(SimIdentity identity, PowerSelection previous)
        {
            if (identity == null || identity.Description == null || identity.SimDescriptionId == 0UL)
            {
                return PowerProgress.Unavailable;
            }

            Skill skill = GetSkill(identity.Description);
            long experience = ReadExperience(skill);
            float proficiency = ReadProficiency(skill);
            long[] ladder = GetRankThresholds(skill);
            RankState rank = PerkProgression.GetRankState(experience, ladder, 0);
            if (previous != null && displayedRevision==ledger.Revision && previous.Available && experience == previous.Experience && proficiency == previous.Proficiency
                && rank.Rank <= (int)previous.Rank && rank.Reached <= previous.Milestones)
            {
                return null;
            }

            PerkRecord record = ledger.ClaimMilestones(identity.SimDescriptionId, experience, ladder);
            if (record == null)
            {
                return PowerProgress.Unavailable;
            }
            displayedRevision=ledger.Revision;
            return PowerProgress.From(identity.SimDescriptionId, experience,
                PerkProgression.GetRankState(experience, ladder, record.Claimed), proficiency, record, Tree);
        }

        private static long ReadExperience(Skill skill)
        {
            return skill == null ? 0L : PerkProgression.ExperienceForSkill(
                skill.SkillPoints, skill.SkillLevel, skill.PointsForNextLevel);
        }

        private static float ReadProficiency(Skill skill)
        {
            if (skill == null || skill.MaxSkillLevel <= 0 || skill.SkillLevel < 0)
            {
                return 0f;
            }

            int maximum = skill.MaxSkillLevel;
            int level = skill.SkillLevel;
            if (level >= maximum)
            {
                return 1f;
            }

            int[] levels = skill.PointsForNextLevel;
            float within = levels != null && level < levels.Length ? skill.Progress : 0f;
            if (float.IsNaN(within) || float.IsInfinity(within))
            {
                within = 0f;
            }
            return (level + Math.Max(0f, Math.Min(1f, within))) / maximum;
        }

        internal int GetAvailablePoints(SimIdentity identity)
        {
            PowerProgress progress = Read(identity);
            return progress.Available ? progress.PowerPoints : 0;
        }

        internal PerkRecord ReadGameplay(SimDescription description, out Rank rank)
        {
            Skill skill = GetSkill(description);
            long xp = ReadExperience(skill);
            long[] ladder = GetRankThresholds(skill);
            PerkRecord record = ledger.ClaimMilestones(description.SimDescriptionId, xp, ladder);
            rank = (Rank)PerkProgression.GetRankState(xp, ladder, record == null ? 0 : record.Claimed).Rank;
            return record;
        }

        private Skill GetSkill(SimDescription description)
        {
            SkillManager skills = description.SkillManager;
            return skills == null ? null : skills.GetElement(skillName);
        }

        private long[] GetRankThresholds(Skill skill)
        {
            if (thresholds == null)
            {
                if (skill != null)
                {
                    thresholds = PerkProgression.RankThresholds(skill.PointsForNextLevel, skill.MaxSkillLevel, rankStarts);
                }
                if (thresholds == null)
                {
                    Skill template = SkillManager.GetStaticSkill(skillName);
                    if (template != null && template != skill)
                    {
                        thresholds = PerkProgression.RankThresholds(template.PointsForNextLevel, template.MaxSkillLevel, rankStarts);
                    }
                }
            }
            return thresholds;
        }
    }

    internal sealed class WitchPerkProgress : PerkProgressSource
    {
        internal WitchPerkProgress() : base(SkillNames.Spellcasting, PerkProgression.WitchRankStarts, WitchProgressStore.Ledger) { }
        internal override OccultTree Tree { get { return WitchTree.Tree; } }
    }

    internal sealed class GeniePerkProgress : PerkProgressSource
    {
        internal GeniePerkProgress() : base(GenieMagicSkill.GenieGuid, PerkProgression.GenieRankStarts, GenieProgressStore.Ledger) { }
        internal override OccultTree Tree { get { return GenieTree.Tree; } }
    }

    internal sealed class FairyPerkProgress : PerkProgressSource
    {
        internal FairyPerkProgress() : base(SkillNames.FairyMagic, PerkProgression.GenieRankStarts, FairyProgressStore.Ledger) { }
        internal override OccultTree Tree { get { return FairyTree.Tree; } }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::Sims3.SimIFace;

    internal sealed class PerkRecord
    {
        private const int Version = 1;
        private const int HeaderSize = 5;

        internal int Claimed;
        internal int Earned;
        internal int Available;
        private readonly Dictionary<uint, int> tiers = new Dictionary<uint, int>();

        // Set only by the UnlockAllPerks developer cheat and saved with the record: every specialization and
        // mutually exclusive choice is held at once and perk-granted features ignore rank. Ordinary records never
        // carry it, so legitimate play keeps every restriction.
        internal const string UnrestrictedKey = "ArcanaCheat.AllPerks";

        internal bool Unrestricted { get { return TierOf(UnrestrictedKey) > 0; } }

        private static uint Hash(string key)
        {
            uint hash = 2166136261;
            for (int i = 0; i < key.Length; i++)
            {
                hash ^= key[i];
                hash *= 16777619;
            }
            return hash;
        }

        internal int TierOf(string perkKey)
        {
            int tier;
            return tiers.TryGetValue(Hash(perkKey), out tier) ? tier : 0;
        }

        internal void SetTier(string perkKey, int tier)
        {
            tiers[Hash(perkKey)] = tier;
        }

        internal int RemoveTier(string perkKey)
        {
            int tier = TierOf(perkKey);
            tiers.Remove(Hash(perkKey));
            return tier;
        }

        internal List<int> Encode()
        {
            List<int> data = new List<int>(HeaderSize + 2 * tiers.Count);
            data.Add(Version);
            data.Add(Claimed);
            data.Add(Earned);
            data.Add(Available);
            data.Add(tiers.Count);
            foreach (KeyValuePair<uint, int> pair in tiers)
            {
                data.Add((int)pair.Key);
                data.Add(pair.Value);
            }
            return data;
        }

        internal static PerkRecord Decode(List<int> data, out bool newer)
        {
            newer = false;
            if (data == null || data.Count < HeaderSize || data[0] < 1)
            {
                return null;
            }
            if (data[0] > Version)
            {
                newer = true;
                return null;
            }

            if (data[4] < 0 || data[4] > (data.Count - HeaderSize) / 2) return null;
            PerkRecord record = new PerkRecord();
            record.Claimed = data[1] & PerkProgression.AllMask;
            record.Earned = PerkProgression.PointsIn(record.Claimed);
            record.Available = Math.Max(0, Math.Min(data[3], record.Earned));
            int count = data[4];
            for (int i = 0; i < count && HeaderSize + 2 * i + 1 < data.Count; i++)
            {
                record.tiers[(uint)data[HeaderSize + 2 * i]] = Math.Max(0, data[HeaderSize + 2 * i + 1]);
            }
            return record;
        }
    }

    internal delegate Dictionary<ulong, List<int>> RecordTable();
    internal delegate bool RecordMigration(PerkRecord record);

    internal sealed class PerkLedger
    {
        internal int Revision {get;private set;}
        private readonly RecordTable table;
        private readonly RecordMigration migrate;

        internal PerkLedger(RecordTable table) : this(table, null)
        {
        }

        internal PerkLedger(RecordTable table, RecordMigration migrate)
        {
            this.table = table;
            this.migrate = migrate;
        }

        private PerkRecord Load(ulong simId, out bool newer)
        {
            newer = false;
            List<int> data;
            PerkRecord record = table().TryGetValue(simId, out data) ? PerkRecord.Decode(data, out newer) : null;
            if (record != null && migrate != null && migrate(record)) Save(simId, record);
            return record;
        }

        private void Save(ulong simId, PerkRecord record)
        {
            table()[simId] = record.Encode();
            Revision++;
        }

        internal PerkRecord ReadCommitted(ulong simId)
        {
            bool newer;
            return Load(simId, out newer);
        }

        internal PerkRecord ClaimMilestones(ulong simId, long xpMilli, long[] thresholds)
        {
            if (simId == 0UL)
            {
                return null;
            }

            bool newer;
            PerkRecord record = Load(simId, out newer);
            if (newer || (record == null && table().ContainsKey(simId)))
            {
                return null;
            }

            bool changed = false;
            if (record == null)
            {
                record = new PerkRecord();
            }
            int reached = PerkProgression.Reached(xpMilli, thresholds);
            for (int i = 0; i < reached; i++)
            {
                int bit = 1 << i;
                if ((record.Claimed & bit) == 0)
                {
                    int award = PerkProgression.PointsFor(i);
                    record.Claimed |= bit;
                    record.Earned += award;
                    record.Available += award;
                    changed = true;
                }
            }
            if (changed)
            {
                Save(simId, record);
            }
            return record;
        }

        internal PerkRecord Purchase(ulong simId, OccultTree tree, Dictionary<string, int> newTiers)
        {
            bool newer;
            PerkRecord record = Load(simId, out newer);
            if (record == null)
            {
                return null;
            }

            int cost = 0;
            foreach (KeyValuePair<string, int> pair in newTiers)
            {
                Perk perk = tree.Find(pair.Key);
                int owned = perk == null ? 0 : record.TierOf(perk.Key);
                if (perk == null || perk.PreviewOnly || pair.Value <= owned || pair.Value > perk.Tiers)
                {
                    return null;
                }
                foreach (Perk rival in perk.Rivals)
                {
                    if (Holds(record, newTiers, rival)) return null;
                }
                if (perk.Requires != null && !Holds(record, newTiers, perk.Requires))
                {
                    return null;
                }
                if (!HoldsAny(record, newTiers, perk.RequiresAny)) return null;
                for (int tier = owned; tier < pair.Value; tier++)
                {
                    cost += perk.Costs[tier];
                }
            }
            if (cost > record.Available)
            {
                return null;
            }

            foreach (KeyValuePair<string, int> pair in newTiers)
            {
                record.SetTier(pair.Key, pair.Value);
            }
            record.Available -= cost;
            Save(simId, record);
            return record;
        }

        // Developer grant (UnlockAllPerks): every catalog perk of the tree at its top tier, ignoring points, rank,
        // prerequisites and mutually exclusive specializations, and marks the record Unrestricted so the rules that
        // normally keep one path active honour all of them. Repeating it changes nothing: tiers are set, not added,
        // and points are untouched, so no bonus can stack. Returns the number of perks newly granted.
        internal int GrantAll(ulong simId, OccultTree tree)
        {
            if (simId == 0UL || tree == null || tree.Ledger != this) return -1;
            bool newer;
            PerkRecord record = Load(simId, out newer);
            if (newer || (record == null && table().ContainsKey(simId))) return -1;
            if (record == null)
            {
                record = new PerkRecord();
                // A brand-new record must be brought up to the current layout first; otherwise the next load would
                // run the migration over the granted perks and refund/remove the current ones it shares keys with.
                if (migrate != null) migrate(record);
            }
            int granted = 0;
            foreach (Perk perk in tree.Perks)
            {
                if (record.TierOf(perk.Key) == 0) granted++;
                if (record.TierOf(perk.Key) < perk.Tiers) record.SetTier(perk.Key, perk.Tiers);
            }
            record.SetTier(PerkRecord.UnrestrictedKey, 1);
            Save(simId, record);
            return granted;
        }

        // Remove only this tree's perks and developer bypass. Keep progression and
        // migration markers, refunding the points actually earned by this Sim.
        internal int RemoveAll(ulong simId, OccultTree tree)
        {
            if (simId == 0UL || tree == null || tree.Ledger != this) return -1;
            bool newer;
            PerkRecord record = Load(simId, out newer);
            if (newer || (record == null && table().ContainsKey(simId))) return -1;
            if (record == null) return 0;
            int removed = 0;
            foreach (Perk perk in tree.Perks)
                if (record.RemoveTier(perk.Key) > 0) removed++;
            record.RemoveTier(PerkRecord.UnrestrictedKey);
            record.Available = record.Earned;
            Save(simId, record);
            return removed;
        }

        private static bool Holds(PerkRecord record, Dictionary<string, int> newTiers, Perk perk)
        {
            int together;
            return perk != null && (record.TierOf(perk.Key) > 0 || (newTiers.TryGetValue(perk.Key, out together) && together > 0));
        }

        private static bool HoldsAny(PerkRecord record, Dictionary<string, int> newTiers, Perk[] options)
        {
            if (options == null || options.Length == 0) return true;
            foreach (Perk option in options)
                if (Holds(record, newTiers, option)) return true;
            return false;
        }
    }

    internal static class WitchProgressStore
    {
        [PersistableStatic]
        internal static Dictionary<ulong, List<int>> sRecords = new Dictionary<ulong, List<int>>();

        internal static readonly PerkLedger Ledger = new PerkLedger(Records);

        private static Dictionary<ulong, List<int>> Records()
        {
            if (sRecords == null)
            {
                sRecords = new Dictionary<ulong, List<int>>();
            }
            return sRecords;
        }
    }

    internal static class FairyProgressStore
    {
        [PersistableStatic]
        internal static Dictionary<ulong, List<int>> sRecords = new Dictionary<ulong, List<int>>();

        internal static readonly PerkLedger Ledger = new PerkLedger(Records);

        private static Dictionary<ulong, List<int>> Records()
        {
            if (sRecords == null)
            {
                sRecords = new Dictionary<ulong, List<int>>();
            }
            return sRecords;
        }
    }

    internal static class GenieProgressStore
    {
        [PersistableStatic]
        internal static Dictionary<ulong, List<int>> sRecords = new Dictionary<ulong, List<int>>();

        internal static readonly PerkLedger Ledger = new PerkLedger(Records, Migrate);

        private const string Marker = "GenieTree15";

        private static bool Migrate(PerkRecord record)
        {
            if (record.TierOf(Marker) > 0) return false;
            int refund = Refund(record, "StolenSecrets", 3)
                + Refund(record, "RawPower", 4)
                + Refund(record, "HomeSweetLamp", 3)
                + Refund(record, "BottledUp", 3)
                + Refund(record, "CushionedFall", 2, 3, 4)
                + Refund(record, "EvenKeel", 4)
                + Refund(record, "Wellspring", 3, 4, 5)
                + Refund(record, "HardLessons", 2, 3, 3)
                + Refund(record, "SilverLining", 3, 3, 4)
                + Refund(record, "FairExchange", 3, 3, 4)
                + Refund(record, "Overdraw", 3, 3, 4)
                + Refund(record, "TemperedMagic", 3, 3, 4)
                + Refund(record, "Unshaken", 3)
                + Refund(record, "ForbiddenLessons", 4)
                + Refund(record, "BindingOath", 4)
                + Refund(record, "Unleashed", 6)
                + Refund(record, "GenieLaw", 6);
            if (record.TierOf("Lampbound") == 0) refund += Refund(record, "SilkenCommand", 4);
            if (record.TierOf("PocketPalace") == 0 && record.TierOf("SilkenCommand") == 0) refund += Refund(record, "HeartsDesire", 4);
            record.SetTier(Marker, 1);
            record.Available = Math.Min(record.Earned, record.Available + refund);
            return true;
        }

        private static int Refund(PerkRecord record, string key, params int[] costs)
        {
            int bought = Math.Min(record.RemoveTier(key), costs.Length);
            int refund = 0;
            for (int tier = 0; tier < bought; tier++) refund += costs[tier];
            return refund;
        }

        private static Dictionary<ulong, List<int>> Records()
        {
            if (sRecords == null)
            {
                sRecords = new Dictionary<ulong, List<int>>();
            }
            return sRecords;
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::System.Reflection;

    // Only around a synchronous native Definition.Test. Preserve its target/safety
    // checks while a marked developer Sim bypasses tunable magic-skill minimums.
    // Never keep this scope across animation, routing or any yielding operation.
    internal sealed class NativePerkTestScope : IDisposable
    {
        private readonly List<FieldInfo> fields=new List<FieldInfo>();
        private readonly List<int> values=new List<int>();
        internal NativePerkTestScope(bool enabled,Type definition)
        {
            if(!enabled || definition==null)return;
            try
            {
                for(Type type=definition;type!=null;type=type.BaseType)
                    for(Type owner=type;owner!=null;owner=owner.DeclaringType)
                        foreach(FieldInfo field in owner.GetFields(BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly))
                        {
                            string name=field.Name;
                            if(field.FieldType!=typeof(int) || field.IsInitOnly || field.IsLiteral || fields.Contains(field))continue;
                            bool minimum=name.StartsWith("kMin",StringComparison.OrdinalIgnoreCase) && name.IndexOf("Level",StringComparison.OrdinalIgnoreCase)>=0;
                            bool magic=name.IndexOf("Skill",StringComparison.OrdinalIgnoreCase)>=0 || name.IndexOf("Magic",StringComparison.OrdinalIgnoreCase)>=0 || name=="kMinLevelForBloom";
                            if(!minimum || !magic)continue;
                            int value=(int)field.GetValue(null);if(value<=0)continue;
                            fields.Add(field);values.Add(value);field.SetValue(null,0);
                        }
            }
            catch {Dispose();throw;}
        }
        public void Dispose()
        {
            for(int i=fields.Count-1;i>=0;i--)fields[i].SetValue(null,values[i]);
            fields.Clear();values.Clear();
        }
    }
}
