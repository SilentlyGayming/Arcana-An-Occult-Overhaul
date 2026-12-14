namespace Arcana
{
    using global::System.Collections.Generic;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.Objects;
    using global::Sims3.Gameplay.Utilities;

    internal static class HauntingEligibility
    {
        // Native CastSpell.Run searches the world, not only the caster's lot.
        internal static bool HasAvailableGhost()
        {
            foreach (Urnstone grave in Sims3.Gameplay.Queries.GetObjects<Urnstone>())
                if (grave.DeadSimsDescription != null && grave.MyGhost == null) return true;
            return false;
        }

        internal static string NoUrns(Sim actor)
        {
            return Localization.LocalizeString(actor.IsFemale, "Gameplay/Excel/Notifications/Notifications:NoUrns");
        }
    }

    internal static class WitchBackfires
    {
        internal static bool TryIntercept(Sim caster, TargetSpell spell, CastingRules rules)
        {
            BuffInstance template;
            if (spell.Backfire == BuffNames.Undefined || !BuffManager.BuffDictionary.TryGetValue((ulong)spell.Backfire, out template) ||
                !Accepts(caster, template))
            {
                return false;
            }

            if (rules.Familiar && RandomUtil.RandomChance(CastingRules.FamiliarProtection))
            {
                return true;
            }
            if (rules.ScapegoatChance == 0f || caster.LotCurrent == null)
            {
                return false;
            }

            List<Sim> eligible = new List<Sim>();
            foreach (Sim sim in caster.LotCurrent.GetSims())
            {
                if (CastingContext.Nearby(caster, sim) && Accepts(sim, template) &&
                    !sim.BuffManager.HasElement(spell.Backfire))
                {
                    eligible.Add(sim);
                }
            }
            if (eligible.Count == 0 || !RandomUtil.RandomChance(rules.ScapegoatChance))
            {
                return false;
            }

            eligible.Sort(delegate(Sim first, Sim second)
            {
                return caster.GetDistanceToObjectSquared(first).CompareTo(caster.GetDistanceToObjectSquared(second));
            });
            foreach (Sim sim in eligible)
            {
                if (sim.BuffManager.AddElement(spell.Backfire, Origin.FromSpell))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool Accepts(Sim sim, BuffInstance template)
        {
            return sim.SimDescription.IsHuman && sim.SimDescription.TeenOrAbove &&
                !sim.SimDescription.IsDead && !sim.SimDescription.IsGhost &&
                sim.BuffManager != null && (sim.SimDescription.GetCASAGSAvailabilityFlags() & template.mBuff.AvailabilityFlags) != 0 &&
                template.mBuff.ShouldAdd(sim.BuffManager, MoodAxis.None, template.EffectValue);
        }
    }

    internal sealed class WitchProfile : CasterProfile
    {
        internal const float NoviceCapacity = 50f;
        internal const float MasterFizzleDuration = 0.80f;
        internal const float ApprenticeDiscount = 0.05f;
        internal const float HighWitchDiscount = 0.05f;

        internal override bool Innate { get { return false; } }
        internal override float BaseAccuracy { get { return 50f; } }
        internal override int HighestLearnableTier { get { return CastingRules.Legendary - 1; } }
        internal override float Capacity(Rank rank) { return NoviceCapacity + 25f * (int)rank; }
        internal override float RankRegeneration(Rank rank) { return rank >= Rank.HighWitch ? 1.15f : rank >= Rank.Adept ? 1.10f : 1f; }
        internal override float FizzleDuration(Rank rank) { return rank >= Rank.Master ? MasterFizzleDuration : 1f; }
        internal override float EarlyTierDiscount(Rank rank) { return rank >= Rank.Apprentice ? ApprenticeDiscount : 0f; }
        internal override float RankDiscount(Rank rank) { return rank == Rank.HighWitch ? HighWitchDiscount : 0f; }
    }
}
