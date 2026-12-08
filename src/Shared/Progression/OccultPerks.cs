namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;

    internal enum Rank
    {
        Novice,
        Apprentice,
        Adept,
        Master,
        HighWitch
    }

    internal class PerkSlot
    {
        internal readonly Rank Rank;
        internal readonly int Column;
        internal readonly float Shift;
        internal bool Ultimate;

        internal PerkSlot(Rank rank, int column, float shift)
        {
            Rank = rank;
            Column = column;
            Shift = shift;
        }

        internal float Lane { get { return Column + Shift; } }
    }

    internal sealed class Perk : PerkSlot
    {
        internal readonly string Key;
        internal readonly string Name;
        internal readonly int[] Costs;
        internal string Tagline;
        internal string[] Descriptions;
        internal Perk Conflict;
        internal Perk[] Excludes;
        internal Perk Requires;
        internal Perk[] RequiresAny;
        internal int Index;
        internal bool PreviewOnly;

        internal uint Face;

        internal Perk(string key, Rank rank, int column, float shift, string name, int[] costs) : base(rank, column, shift)
        {
            Key = key;
            Name = name;
            Costs = costs;
        }

        internal int Tiers { get { return Costs.Length; } }

        // Every perk that cannot be held together with this one.
        internal Perk[] Rivals
        {
            get
            {
                List<Perk> rivals = new List<Perk>();
                if (Conflict != null) rivals.Add(Conflict);
                if (Excludes != null) rivals.AddRange(Excludes);
                return rivals.ToArray();
            }
        }

        internal string Describe(int tier, string simName)
        {
            int shown = PreviewIndex(tier);
            return Descriptions[shown].Replace("{name}", simName);
        }

        internal int PreviewIndex(int tier)
        {
            return Math.Min(Math.Max(tier, 0), Descriptions.Length - 1);
        }
    }

    internal delegate TooltipModifier[] PerkBenefits(Perk perk, int descriptionIndex);

    internal sealed class PerkConnection
    {
        internal readonly PerkSlot[] Lower;
        internal readonly PerkSlot[] Upper;
        internal readonly uint Color;

        internal PerkConnection(PerkSlot[] lower, PerkSlot[] upper, uint color)
        {
            Lower = lower;
            Upper = upper;
            Color = color;
        }
    }

    internal sealed class PerkFoundation
    {
        internal readonly PerkSlot[] Lower;
        internal readonly PerkSlot[] Upper;
        // Shared foundation geometry only; PowerPage supplies the occult accent for every segment.

        internal PerkFoundation(PerkSlot[] lower, PerkSlot[] upper)
        {
            Lower = lower;
            Upper = upper;
        }
    }

    internal sealed class PerkPath
    {
        internal readonly string Name;
        internal readonly PerkSlot Entry;

        internal PerkPath(string name, PerkSlot entry)
        {
            Name = name;
            Entry = entry;
        }
    }

    internal sealed class OccultTree
    {
        internal readonly string Name;
        internal readonly string PointsName;
        internal readonly string PointsHelp;
        internal readonly string[] RankNames;
        private readonly string[] rankTitles;
        internal readonly Perk[] Perks;
        internal readonly uint IdBase;
        internal readonly PerkLedger Ledger;
        internal string[] RankUnlocks;
        internal PerkBenefits Benefits;
        internal PerkConnection[] Connections;
        internal PerkFoundation Foundation;
        internal PerkPath[] Paths;
        internal PerkSlot[] Blanks = new PerkSlot[0];
        internal uint FoundationColor;
        internal bool HasUltimateRow;

        internal OccultTree(uint idBase, string textPrefix, PerkLedger ledger, string name, string pointsName, string pointsHelp,
            string[] rankNames, string[] rankTitles, Perk[] perks)
        {
            IdBase = idBase;
            Ledger = ledger;
            Name = name;
            PointsName = pointsName;
            PointsHelp = pointsHelp;
            RankNames = rankNames;
            this.rankTitles = rankTitles;
            Perks = perks;
            for (int i = 0; i < perks.Length; i++)
            {
                perks[i].Index = i;
                string[] entry = PerkText.Entry(textPrefix, perks[i].Key, perks[i].Tiers);
                perks[i].Tagline = entry[0];
                perks[i].Descriptions = new string[entry.Length - 1];
                Array.Copy(entry, 1, perks[i].Descriptions, 0, entry.Length - 1);
            }
        }

        internal TooltipModifier[] BenefitsFor(Perk perk, int descriptionIndex)
        {
            return Benefits == null ? new TooltipModifier[0] : Benefits(perk, descriptionIndex);
        }

        internal string RankTitle(int rank)
        {
            int index = ClampRank(rank);
            return rankTitles == null
                ? JournalText.Format("Arcana.Common.RankTitle", RankNames[index], Name) : rankTitles[index];
        }

        private int ClampRank(int rank)
        {
            return rank < 0 ? 0 : (rank >= RankNames.Length ? RankNames.Length - 1 : rank);
        }

        internal string RankLabel(int rank)
        {
            rank = ClampRank(rank);
            return rank == RankNames.Length - 1 ? RankTitle(rank) : RankNames[rank];
        }

        internal Perk Find(string key)
        {
            foreach (Perk perk in Perks)
            {
                if (perk.Key == key)
                {
                    return perk;
                }
            }
            return null;
        }

        internal uint Id(PageControl kind, int index)
        {
            return IdBase + (uint)kind * 0x100 + (uint)index;
        }
    }

    internal enum PageControl
    {
        Tile = 0,
        Counter = 1,
        CounterPlate = 2,
        Cost = 3,
        CostPlate = 4,
        RankMarker = 5,
        Page = 6,
        CostIcon = 7,
        Icon = 8,
        Edge = 9,
        Connection = 10,
        PathCaption = 11
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::Sims3.UI.Hud;

    internal sealed class PowerSelection
    {
        private enum Block
        {
            None,
            Unavailable,
            PreviewOnly,
            Rank,
            Complete,
            Conflict,
            Requires,
            AnyRequires,
            Points
        }

        private readonly OccultTree tree;
        private readonly int[] acquired;
        private readonly int[] staged;
        private readonly ulong simId;
        private int powerPoints;
        private int earned;
        private int milestones;

        internal Rank Rank;
        internal float RankProgress;
        internal float Proficiency { get; private set; }
        internal bool Available;
        internal long Experience;

        internal string SimName = JournalText.Get("Arcana.Common.ThisSim");

        internal PowerSelection(ulong simId, PowerProgress progress, OccultTree tree)
        {
            this.tree = tree;
            this.simId = simId;
            acquired = new int[tree.Perks.Length];
            staged = new int[tree.Perks.Length];
            Apply(progress);
        }

        internal ulong SimDescriptionId { get { return simId; } }
        internal OccultTree Tree { get { return tree; } }
        internal int Milestones { get { return milestones; } }

        internal bool Update(PowerProgress progress)
        {
            if (progress.Available && progress.SimDescriptionId != simId)
            {
                return false;
            }

            bool changed = Available != progress.Available || Rank != progress.Rank || powerPoints != progress.PowerPoints
                || earned != progress.Earned || milestones != progress.Milestones || Proficiency != progress.Proficiency
                || (int)(RankProgress * 200f) != (int)(progress.RankProgress * 200f);
            Apply(progress);
            return changed;
        }

        private void Apply(PowerProgress progress)
        {
            Available = progress.Available;
            Experience = progress.Experience;
            Rank = progress.Rank;
            RankProgress = progress.RankProgress;
            Proficiency = progress.Proficiency;
            powerPoints = progress.PowerPoints;
            earned = progress.Earned;
            milestones = progress.Milestones;
            foreach (Perk perk in tree.Perks)
            {
                int tier;
                acquired[perk.Index] = progress.Acquired.TryGetValue(perk.Key, out tier) ? tier : 0;
            }
            if (!Available)
            {
                Array.Clear(staged, 0, staged.Length);
            }
        }

        internal int Acquired(Perk perk) { return acquired[perk.Index]; }
        internal int Staged(Perk perk) { return staged[perk.Index]; }
        internal int Tier(Perk perk) { return Acquired(perk) + Staged(perk); }

        internal int PowerPointsLeft { get { return powerPoints - PendingPowerCost; } }

        internal int PendingPowerCost
        {
            get
            {
                int total = 0;
                foreach (Perk perk in tree.Perks)
                {
                    for (int tier = Acquired(perk); tier < Tier(perk); tier++)
                    {
                        total += perk.Costs[tier];
                    }
                }
                return total;
            }
        }

        private Block Blocked(Perk perk)
        {
            if (perk.PreviewOnly) return Block.PreviewOnly;
            if (!Available)
            {
                return Block.Unavailable;
            }
            if (perk.Rank > Rank)
            {
                return Block.Rank;
            }
            int tier = Tier(perk);
            if (tier >= perk.Tiers)
            {
                return Block.Complete;
            }
            if (HeldRival(perk) != null)
            {
                return Block.Conflict;
            }
            if (perk.Requires != null && Tier(perk.Requires) == 0)
            {
                return Block.Requires;
            }
            if (!HasAnyRequirement(perk))
            {
                return Block.AnyRequires;
            }
            return PowerPointsLeft < perk.Costs[tier] ? Block.Points : Block.None;
        }

        private Perk HeldRival(Perk perk)
        {
            foreach (Perk rival in perk.Rivals)
                if (Tier(rival) > 0) return rival;
            return null;
        }

        private bool HasAnyRequirement(Perk perk)
        {
            if (perk.RequiresAny == null || perk.RequiresAny.Length == 0) return true;
            foreach (Perk option in perk.RequiresAny)
                if (Tier(option) > 0) return true;
            return false;
        }

        internal bool CanStage(Perk perk)
        {
            return Blocked(perk) == Block.None;
        }

        internal bool ShortOnPoints(Perk perk)
        {
            return Blocked(perk) == Block.Points;
        }

        internal int PendingCount
        {
            get
            {
                int total = 0;
                foreach (Perk perk in tree.Perks)
                {
                    total += Staged(perk);
                }
                return total;
            }
        }

        internal string Requirement(Perk perk)
        {
            switch (Blocked(perk))
            {
                case Block.PreviewOnly: return JournalText.Get("Arcana.Journal.Perks.Requirement.PreviewOnly");
                case Block.Rank: return JournalText.Format("Arcana.Journal.Perks.Requirement.Rank", tree.RankTitle((int)perk.Rank));
                case Block.Requires: return JournalText.Format("Arcana.Journal.Perks.Requirement.Perk", perk.Requires.Name);
                case Block.Complete: return null;
                case Block.Points: return null;
                default: return null;
            }
        }

        internal bool StageNext(Perk perk)
        {
            if (!CanStage(perk))
            {
                return false;
            }
            staged[perk.Index]++;
            return true;
        }

        internal void DiscardStaged()
        {
            Array.Clear(staged, 0, staged.Length);
        }

        internal bool Commit()
        {
            if (!Available)
            {
                return false;
            }

            Dictionary<string, int> purchased = new Dictionary<string, int>();
            foreach (Perk perk in tree.Perks)
            {
                if (staged[perk.Index] > 0)
                {
                    if (perk.Rank > Rank)
                    {
                        return false;
                    }
                    purchased[perk.Key] = Tier(perk);
                }
            }
            if (purchased.Count == 0)
            {
                return false;
            }

            PerkRecord record = tree.Ledger.Purchase(simId, tree, purchased);
            if (record == null)
            {
                return false;
            }

            Array.Clear(staged, 0, staged.Length);
            powerPoints = record.Available;
            foreach (Perk perk in tree.Perks)
            {
                acquired[perk.Index] = record.TierOf(perk.Key);
            }
            FairyNeeds.RefreshAll();
            return true;
        }
    }

    internal sealed class PowerProgress
    {
        internal readonly ulong SimDescriptionId;
        internal readonly long Experience;
        internal readonly Rank Rank;
        internal readonly float RankProgress;
        internal readonly float Proficiency;
        internal readonly int PowerPoints;
        internal readonly int Earned;
        internal readonly int Milestones;
        internal readonly Dictionary<string, int> Acquired;
        internal readonly bool Available;

        internal static readonly PowerProgress Unavailable = new PowerProgress(0UL, PerkProgressSource.NoExperience,
            Rank.Novice, 0f, 0f, 0, 0, 0, new Dictionary<string, int>(), false);

        private PowerProgress(ulong simDescriptionId, long experience, Rank rank, float rankProgress, float proficiency, int powerPoints,
            int earned, int milestones, Dictionary<string, int> acquired, bool available)
        {
            SimDescriptionId = simDescriptionId;
            Experience = experience;
            Rank = rank;
            RankProgress = rankProgress;
            Proficiency = proficiency;
            PowerPoints = powerPoints;
            Earned = earned;
            Milestones = milestones;
            Acquired = acquired;
            Available = available;
        }

        internal static PowerProgress From(ulong simDescriptionId, long experience, RankState state, float proficiency, PerkRecord record,
            OccultTree tree)
        {
            Dictionary<string, int> acquired = new Dictionary<string, int>();
            foreach (Perk perk in tree.Perks)
            {
                int tier = record.TierOf(perk.Key);
                if (tier > 0)
                {
                    acquired[perk.Key] = Math.Min(tier, perk.Tiers);
                }
            }
            return new PowerProgress(simDescriptionId, experience, (Rank)state.Rank, state.Progress, proficiency, record.Available,
                record.Earned, state.Reached, acquired, true);
        }
    }

    internal delegate int PointsReader(SimIdentity identity);

    internal static class PerkPoints
    {
        private sealed class Source
        {
            internal readonly OccultTypes Occult;
            internal readonly PointsReader Read;

            internal Source(OccultTypes occult, PointsReader read)
            {
                Occult = occult;
                Read = read;
            }
        }

        private static readonly Source[] sources =
        {
            new Source(OccultTypes.Witch, PerkProgressSource.Witch.GetAvailablePoints),
            new Source(OccultTypes.Genie, PerkProgressSource.Genie.GetAvailablePoints),
            new Source(OccultTypes.Fairy, PerkProgressSource.Fairy.GetAvailablePoints)
        };

        internal static bool Applies(OccultTypes occults)
        {
            foreach (Source source in sources)
            {
                if ((occults & source.Occult) != OccultTypes.None)
                {
                    return true;
                }
            }
            return false;
        }

        internal static int Available(SimIdentity identity)
        {
            int total = 0;
            foreach (Source source in sources)
            {
                if ((identity.Occults & source.Occult) != OccultTypes.None)
                {
                    total += source.Read(identity);
                }
            }
            return total;
        }
    }
}
