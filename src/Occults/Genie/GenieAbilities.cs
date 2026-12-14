namespace Arcana
{
    using global::System;
    using global::System.Collections;
    using global::System.Collections.Generic;
    using global::System.Reflection;
    using global::Sims3.Gameplay;
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.Careers;
    using global::Sims3.Gameplay.CelebritySystem;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.DreamsAndPromises;
    using global::Sims3.Gameplay.EventSystem;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Interfaces;
    using global::Sims3.Gameplay.Objects;
    using global::Sims3.Gameplay.Objects.HobbiesSkills;
    using global::Sims3.Gameplay.Objects.Rewards;
    using global::Sims3.Gameplay.Opportunities;
    using global::Sims3.Gameplay.Pools;
    using global::Sims3.Gameplay.Skills;
    using global::Sims3.Gameplay.Socializing;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;
    using global::Sims3.SimIFace.Enums;
    using global::Sims3.UI;
    using global::Sims3.UI.Controller;
    using global::Sims3.UI.Hud;

    internal enum Blessing
    {
        Fortune,
        Vitality,
        Inspiration,
        Harmony,
        Protection
    }

    internal static class BlessingRules
    {
        internal const int Count = 5;
        internal const float Cost = 40f;
        internal const float Hours = 12f;
        internal const float DesiredHours = 24f;
        internal const float DesireCooldownDays = 3f;
        internal const float CooldownHours = 48f;
        internal const float DesireLiking = 15f;
        internal const float WrongDesireLiking = -10f;
        internal const float FulfilledHours = 24f;
        internal const float LostInTranslationHours = 6f;
        internal const float IncomeBonus = 0.10f;
        internal const float NeedDecay = 0.75f;
        internal const float AthleticLearning = 0.20f;
        internal const float FatigueBuildup = 0.25f;
        internal const float FatigueRecovery = 2f;
        internal const float LearningBonus = 0.20f;
        internal const float ResearchBonus = 0.20f;
        internal const float SocialMoodletDuration = 0.50f;
        internal const float ResistChance = 40f;
        internal const float MagicMoodletDuration = 0.50f;
        internal const float FightBonus = 0.20f;
        internal const float FightCap = 0.95f;
        internal const float CreativeSpeed = 0.20f;
        internal const float CreativeQualityChance = 50f;
        internal const float NovelLookahead = 3f;
        internal const float HarmonyGain = 1.25f;
        internal const float HarmonyLoss = 0.75f;
        internal const float LikingLimit = 100f;

        internal static bool ShieldsSpell(int tier, bool sameSim)
        {
            return !sameSim && tier < CastingRules.Legendary;
        }

        internal static float Shortened(float before, float after, bool fresh, float factor)
        {
            if (fresh) return after * factor;
            return after > before ? before + (after - before) * factor : after;
        }

        internal static bool NearlyFinished(float progress, float gained)
        {
            return gained > 0f && progress < 100f && progress + gained * NovelLookahead >= 100f;
        }

        internal static bool OwnLuck(bool fromGenie, float timeout, float blessingMinutes)
        {
            return fromGenie && timeout >= 0f && Math.Abs(timeout - blessingMinutes) <= 2f;
        }

        internal static float ClampLiking(float liking)
        {
            return Math.Max(-LikingLimit, Math.Min(LikingLimit, liking));
        }

        internal static bool Attributed(float before, float change, float now)
        {
            return change != 0f && Math.Abs(ClampLiking(before + change) - now) < 0.01f;
        }

        internal static float Harmonized(float before, float change)
        {
            return ClampLiking(before + change * (change > 0f ? HarmonyGain : HarmonyLoss));
        }

        internal static readonly string[] Names = { "Fortune", "Vitality", "Inspiration", "Harmony", "Protection" };

        internal static float CostFor(CastingRules rules)
        {
            return Cost * rules.AbilityCostFactor;
        }

        internal static long Duration(bool desired)
        {
            return SimClock.ConvertToTicks(desired ? DesiredHours : Hours, TimeUnit.Hours);
        }

        internal static bool CanBless(long cooldownEnds, long[] ends, long now)
        {
            return cooldownEnds <= now && Survivor(ends, now) < 0;
        }

        internal static long CooldownEnds(long now)
        {
            return now + SimClock.ConvertToTicks(CooldownHours, TimeUnit.Hours);
        }

        internal static int Survivor(long[] ends, long now)
        {
            int keep = -1;
            for (int index = 0; index < ends.Length; index++)
                if (ends[index] > now && (keep < 0 || ends[index] > ends[keep])) keep = index;
            return keep;
        }

        internal static bool CanReveal(long askedAt, long now)
        {
            return askedAt <= 0 || now >= askedAt + SimClock.ConvertToTicks(DesireCooldownDays * 24f, TimeUnit.Hours);
        }

        internal static int Bonus(int amount)
        {
            return amount <= 0 ? 0 : (int)Math.Round(amount * IncomeBonus, MidpointRounding.AwayFromZero);
        }

        internal static bool EarnedIncome(GotPaidEvent.PayType type)
        {
            return type != GotPaidEvent.PayType.kCareerRetirementPay && type != GotPaidEvent.PayType.kCareerVacationPay;
        }
    }

    internal enum DesireOutcome
    {
        None,
        Correct,
        Incorrect
    }

    internal static class GenieBlessings
    {
        private static readonly CommodityKind[] Needs =
            { CommodityKind.Hunger, CommodityKind.Bladder, CommodityKind.Energy, CommodityKind.Social, CommodityKind.Fun, CommodityKind.Hygiene };
        private static readonly Origin[] SocialOrigins =
        {
            Origin.FromSocialization, Origin.FromFight, Origin.FromFightInPublic, Origin.FromLosingFight, Origin.FromRejectedWooHooOffHome,
            Origin.FromBeingRejectedAsClient, Origin.FromSociallyAwkwardTrait, Origin.FromBartenderArgueGnubb
        };
        private static readonly Origin[] NativeMagicOrigins = { Origin.FromGhostHaunting, Origin.FromFairy, Origin.FromFailedFairyTrap };
        private static readonly string[] HostileSpells = { "ice_blast", "fire_blast", "toadification" };

        [Persistable(false)] private static readonly Dictionary<ulong, Effects> active = new Dictionary<ulong, Effects>();
        [Persistable(false)] private static EventListener paid, buffs, painting;

        private sealed class Effects
        {
            internal SimDescription Owner;
            internal bool Learning;
            internal float LastFatigue = float.NaN;
            internal object Work;
            internal float Progress = float.NaN;
            internal WrittenBookData Armed;
            internal BuffInstance Luck;
            internal long LuckEnds;
            internal readonly List<PendingBuff> Pending = new List<PendingBuff>();
            internal readonly Dictionary<Motive, KeyValuePair<MotiveTuning, MotiveTuning>> Tunings =
                new Dictionary<Motive, KeyValuePair<MotiveTuning, MotiveTuning>>();
        }

        private sealed class PendingBuff
        {
            internal BuffNames Guid;
            internal BuffInstance Prior;
            internal float Before;
            internal long Stamp;
        }

        private sealed class SpellShield
        {
            internal readonly Dictionary<BuffNames, KeyValuePair<BuffInstance, float>> Before = new Dictionary<BuffNames, KeyValuePair<BuffInstance, float>>();
        }

        internal static BuffNames Moodlet(Blessing kind)
        {
            return WishBuffs.Id("Blessing" + BlessingRules.Names[(int)kind]);
        }

        internal static string Name(Blessing kind)
        {
            return JournalText.Get("Arcana.Genie.Blessing." + BlessingRules.Names[(int)kind] + ".Name");
        }

        internal static void Start()
        {
            Stop();
            paid = EventTracker.AddListener(EventTypeId.kGotPaid, OnPaid);
            buffs = EventTracker.AddListener(EventTypeId.kGotBuff, OnBuff);
            painting = EventTracker.AddListener(EventTypeId.kStartedPainting, OnPainting);
            HeartsDesireLedger.Migrate();
            try { FightBlessing.Install(); }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Installing the Blessing of Vitality fight bonus", error); }
        }

        internal static void Stop()
        {
            MagicLifecycle.RemoveListener(ref paid);
            MagicLifecycle.RemoveListener(ref buffs);
            MagicLifecycle.RemoveListener(ref painting);
            FightBlessing.Remove();
            HarmonyBlessing.Remove();
            foreach (Effects effects in active.Values)
            {
                RestoreTunings(effects);
                Disarm(effects, WishState.Read(effects.Owner, false));
            }
            active.Clear();
        }

        internal static bool Has(Sim sim, Blessing kind)
        {
            WishRecord record = sim == null ? null : WishState.Read(sim.SimDescription, false);
            return record != null && BlessingRules.Survivor(record.Blessings(), SimClock.CurrentTicks) == (int)kind;
        }

        internal static bool CanReceive(Sim actor, Sim target)
        {
            return actor != null && target != null && actor != target && !target.HasBeenDestroyed && target.SimDescription != null &&
                target.SimDescription.IsHuman && target.SimDescription.TeenOrAbove && target.BuffManager != null;
        }

        internal static bool Unlocked(Sim actor)
        {
            return GenieAbilities.IsGenie(actor) && actor.SimDescription != null && GeniePerks.Owns(actor.SimDescription, "HeartsDesire") &&
                MagicCasters.ReadRules(actor).Lampbound;
        }

        internal static bool CanBless(Sim target)
        {
            WishRecord record = target == null ? null : WishState.Read(target.SimDescription, false);
            return record == null || BlessingRules.CanBless(record.BlessingCooldownEnds, record.Blessings(), SimClock.CurrentTicks);
        }

        internal static bool Affordable(Sim actor)
        {
            CastingRules rules = MagicCasters.ReadRules(actor);
            return MagicCasters.AvailablePower(actor, rules) + 0.005f >= BlessingRules.CostFor(rules);
        }

        internal static bool Grant(Sim genie, Sim target, Blessing kind)
        {
            CastingRules rules = MagicCasters.ReadRules(genie);
            float cost = BlessingRules.CostFor(rules);
            if (!CanReceive(genie, target) || MagicCasters.AvailablePower(genie, rules) + 0.005f < cost) return false;
            WishRecord record = WishState.Read(target.SimDescription, true);
            if (record == null) return false;
            long now = SimClock.CurrentTicks;
            if (!BlessingRules.CanBless(record.BlessingCooldownEnds, record.Blessings(), now)) return false;
            DesireOutcome outcome = Outcome(record, genie.SimDescription.SimDescriptionId, kind, now);
            int index = (int)kind;
            long[] ends = record.Blessings();
            long[] previous = (long[])ends.Clone();
            Array.Clear(ends, 0, ends.Length);
            ends[index] = now + BlessingRules.Duration(outcome == DesireOutcome.Correct);
            bool applied = false;
            try
            {
                if (SyncMoodlet(target, Moodlet(kind), ends[index] - now))
                {
                    Update(target, record);
                    applied = true;
                }
            }
            finally
            {
                if (!applied) Revert(target, record, previous);
            }
            if (!applied) return false;
            record.BlessingCooldownEnds = BlessingRules.CooldownEnds(now);
            if (outcome != DesireOutcome.None) record.DesireOpen = false;
            MagicCasters.SpendInnate(genie, rules, cost);
            ShowOutcome(genie, target, kind, outcome);
            JournalBootstrap.RefreshMeter();
            return true;
        }

        private static void Revert(Sim target, WishRecord record, long[] previous)
        {
            Array.Copy(previous, record.Blessings(), previous.Length);
            try { Update(target, record); }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Reverting a Genie Blessing", error); }
        }

        private static DesireOutcome Outcome(WishRecord record, ulong genie, Blessing kind, long now)
        {
            if (!record.DesireOpen || record.DesireGenie != genie || BlessingRules.CanReveal(record.DesireAsked, now)) return DesireOutcome.None;
            return record.Desire == (int)kind + 1 ? DesireOutcome.Correct : DesireOutcome.Incorrect;
        }

        private static void ShowOutcome(Sim genie, Sim target, Blessing kind, DesireOutcome outcome)
        {
            string first = target.SimDescription.FirstName;
            if (outcome == DesireOutcome.None)
            {
                WishFeedback.Show(genie, target, "Arcana.Genie.Blessing." + BlessingRules.Names[(int)kind] + ".Granted", first);
                return;
            }
            bool correct = outcome == DesireOutcome.Correct;
            ChangeLiking(genie, target, correct ? BlessingRules.DesireLiking : BlessingRules.WrongDesireLiking);
            GenieOutcomeBuffs.Give(target, correct ? "HeartsDesireFulfilled" : "LostInTranslation",
                correct ? BlessingRules.FulfilledHours : BlessingRules.LostInTranslationHours);
            WishFeedback.Show(genie, target, correct ? "Arcana.Genie.HeartsDesire.Fulfilled" : "Arcana.Genie.HeartsDesire.Mistaken", first);
        }

        private static void ChangeLiking(Sim genie, Sim target, float amount)
        {
            Relationship relationship = Relationship.Get(genie, target, true);
            if (relationship == null || relationship.LTR == null) return;
            relationship.LTR.SetLiking(relationship.LTR.Liking + amount);
        }

        internal static bool CanReveal(Sim target)
        {
            WishRecord record = target == null ? null : WishState.Read(target.SimDescription, false);
            return record == null || BlessingRules.CanReveal(record.DesireAsked, SimClock.CurrentTicks);
        }

        internal static bool Reveal(Sim genie, Sim target)
        {
            WishRecord record = WishState.Read(target.SimDescription, true);
            long now = SimClock.CurrentTicks;
            if (record == null || !BlessingRules.CanReveal(record.DesireAsked, now)) return false;
            Blessing kind = DesireScores.Pick(target);
            record.Desire = (int)kind + 1;
            record.DesireGenie = genie.SimDescription.SimDescriptionId;
            record.DesireAsked = now;
            record.DesireOpen = true;
            string line = JournalText.Get("Arcana.Genie.HeartsDesire." + BlessingRules.Names[(int)kind] + "." + RandomUtil.GetInt(1, 4));
            WishFeedback.Show(genie, target, "Arcana.Genie.HeartsDesire.Response", target.SimDescription.FirstName, line);
            return true;
        }

        internal static void Update(Sim sim, WishRecord record)
        {
            ulong id = sim.SimDescription.SimDescriptionId;
            long now = SimClock.CurrentTicks;
            long[] ends = record.Blessings();
            int keep = BlessingRules.Survivor(ends, now);
            bool any = false;
            for (int index = 0; index < ends.Length; index++)
            {
                if (index != keep) ends[index] = 0;
                bool on = ends[index] > now;
                if (!SyncMoodlet(sim, Moodlet((Blessing)index), on ? ends[index] - now : 0)) on = false;
                if (!on) ends[index] = 0;
                any |= on;
            }
            if (record.DesireOpen && BlessingRules.CanReveal(record.DesireAsked, now)) record.DesireOpen = false;
            Effects effects;
            active.TryGetValue(id, out effects);
            if (effects != null && effects.Owner != sim.SimDescription)
            {
                active.Remove(id);
                effects = null;
            }
            if (record.AdviceLent && (effects == null || effects.Armed == null)) Reclaim(sim, record);
            if (!any && effects == null && record.AthleticBonus == 0f) return;
            if (effects == null)
            {
                effects = new Effects();
                effects.Owner = sim.SimDescription;
                active[id] = effects;
            }
            bool vitality = ends[(int)Blessing.Vitality] > now;
            bool inspiration = ends[(int)Blessing.Inspiration] > now;
            SettleDurations(sim, effects);
            ApplyLuck(sim, effects, ends[(int)Blessing.Fortune] - now);
            ApplyLearning(sim, effects, record, vitality, inspiration);
            ApplyVitality(sim, effects, vitality);
            ApplyCreativeSpeed(sim, effects, record, inspiration);
            try
            {
                if (inspiration) MealBlessing.Season(sim);
            }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Applying the Blessing of Inspiration to a meal", error); }
            if (!any)
            {
                RestoreTunings(effects);
                active.Remove(id);
            }
        }

        private static bool SyncMoodlet(Sim sim, BuffNames id, long remaining)
        {
            BuffInstance existing = sim.BuffManager.GetElement(id);
            if (remaining <= 0)
            {
                if (existing != null) sim.BuffManager.RemoveElement(id);
                return true;
            }
            float minutes = SimClock.ConvertFromTicks(remaining, TimeUnit.Minutes);
            if (existing != null)
            {
                if (Math.Abs(existing.TimeoutCount - minutes) > 1f) existing.TimeoutCount = minutes;
                return true;
            }
            BuffInstance template;
            if (!BuffManager.BuffDictionary.TryGetValue((ulong)id, out template))
            {
                JournalBootstrap.ReportOnce("Genie Blessing moodlet is not registered: " + id, new InvalidOperationException());
                return false;
            }
            if (sim.BuffManager.AddElementIgnoreDelay(id, template.EffectValue, minutes, Origin.FromGenie) && sim.BuffManager.HasElement(id)) return true;
            JournalBootstrap.ReportOnce("The game refused the Genie Blessing moodlet " + id, new InvalidOperationException());
            return false;
        }

        private static void ApplyLuck(Sim sim, Effects effects, long remaining)
        {
            if (remaining <= 0)
            {
                ReleaseLuck(sim, effects);
                return;
            }
            if (sim.BuffManager.HasElement(BuffNames.FeelingUnlucky)) return;
            float minutes = SimClock.ConvertFromTicks(remaining, TimeUnit.Minutes);
            BuffInstance lucky = sim.BuffManager.GetElement(BuffNames.FeelingLucky);
            if (lucky == null)
            {
                if (!LuckMoodlet.Add(sim, BuffNames.FeelingLucky, minutes, Origin.FromGenie)) return;
                effects.Luck = sim.BuffManager.GetElement(BuffNames.FeelingLucky);
                effects.LuckEnds = 0;
                return;
            }
            if (lucky != effects.Luck)
            {
                effects.Luck = lucky;
                effects.LuckEnds = BlessingRules.OwnLuck(lucky.BuffOrigin == Origin.FromGenie, lucky.TimeoutCount, minutes)
                    ? 0 : lucky.TimeoutCount < 0f ? -1 : SimClock.CurrentTicks + SimClock.ConvertToTicks(lucky.TimeoutCount, TimeUnit.Minutes);
            }
            if (effects.LuckEnds >= 0 && lucky.TimeoutCount < minutes - 1f) lucky.TimeoutCount = minutes;
        }

        private static void ReleaseLuck(Sim sim, Effects effects)
        {
            BuffInstance lucky = effects.Luck;
            long ends = effects.LuckEnds;
            effects.Luck = null;
            effects.LuckEnds = 0;
            if (lucky == null || sim.BuffManager.GetElement(BuffNames.FeelingLucky) != lucky || ends < 0) return;
            long now = SimClock.CurrentTicks;
            if (ends > now) lucky.TimeoutCount = SimClock.ConvertFromTicks(ends - now, TimeUnit.Minutes);
            else sim.BuffManager.RemoveElement(BuffNames.FeelingLucky);
        }

        private static void ApplyLearning(Sim sim, Effects effects, WishRecord record, bool vitality, bool inspiration)
        {
            SkillManager skills = sim.SimDescription.SkillManager;
            if (skills == null) return;
            if (inspiration != effects.Learning)
            {
                skills.mOverallModifier += inspiration ? BlessingRules.LearningBonus : -BlessingRules.LearningBonus;
                effects.Learning = inspiration;
            }
            float athletic = vitality && !inspiration ? BlessingRules.AthleticLearning : 0f;
            if (athletic == record.AthleticBonus) return;
            skills.ChangeSkillGainModifier(SkillNames.Athletic, athletic - record.AthleticBonus);
            record.AthleticBonus = athletic;
        }

        private static void ApplyVitality(Sim sim, Effects effects, bool vitality)
        {
            if (sim.Motives == null) return;
            if (!vitality)
            {
                RestoreTunings(effects);
                effects.LastFatigue = float.NaN;
                return;
            }
            foreach (CommodityKind need in Needs) Scale(sim.Motives.GetMotive(need), effects, BlessingRules.NeedDecay);
            Motive fatigue = sim.Motives.GetMotive(CommodityKind.Fatigue);
            Scale(fatigue, effects, BlessingRules.FatigueRecovery);
            if (fatigue == null) return;
            float value = sim.Motives.GetValue(CommodityKind.Fatigue);
            if (!float.IsNaN(effects.LastFatigue) && value > effects.LastFatigue)
            {
                sim.Motives.ChangeValue(CommodityKind.Fatigue, -(value - effects.LastFatigue) * BlessingRules.FatigueBuildup);
                value = sim.Motives.GetValue(CommodityKind.Fatigue);
            }
            effects.LastFatigue = value;
        }

        private static void ApplyCreativeSpeed(Sim sim, Effects effects, WishRecord record, bool inspiration)
        {
            object work = null;
            float progress = float.NaN;
            if (inspiration && CreativeWork.Read(sim, out work, out progress) && work == effects.Work && progress > effects.Progress)
            {
                float gained = progress - effects.Progress;
                Arm(effects, record, work as WrittenBookData, progress, gained);
                progress += gained * BlessingRules.CreativeSpeed;
                CreativeWork.Write(work, progress);
            }
            if (effects.Armed != null && (object)effects.Armed != work) Disarm(effects, record);
            effects.Work = work;
            effects.Progress = progress;
        }

        private static void Arm(Effects effects, WishRecord record, WrittenBookData book, float progress, float gained)
        {
            if (book == null || effects.Armed != null || book.HasReceivedAdviceFromBoss || !BlessingRules.NearlyFinished(progress, gained)) return;
            record.AdviceLent = true;
            book.HasReceivedAdviceFromBoss = true;
            effects.Armed = book;
        }

        private static void Disarm(Effects effects, WishRecord record)
        {
            if (effects.Armed != null) effects.Armed.HasReceivedAdviceFromBoss = false;
            effects.Armed = null;
            if (record != null) record.AdviceLent = false;
        }

        private static void Reclaim(Sim sim, WishRecord record)
        {
            WrittenBookData book = CreativeWork.Novel(sim);
            if (book != null) book.HasReceivedAdviceFromBoss = false;
            record.AdviceLent = false;
        }

        private static void Scale(Motive motive, Effects effects, float factor)
        {
            if (motive == null || motive.Tuning == null) return;
            KeyValuePair<MotiveTuning, MotiveTuning> current;
            if (effects.Tunings.TryGetValue(motive, out current) && motive.Tuning == current.Value) return;
            MotiveTuning original = motive.Tuning;
            MotiveTuning scaled = MotiveDecay.Scaled(original, factor);
            if (scaled == null) return;
            motive.Tuning = scaled;
            effects.Tunings[motive] = new KeyValuePair<MotiveTuning, MotiveTuning>(original, scaled);
        }

        private static void RestoreTunings(Effects effects)
        {
            foreach (KeyValuePair<Motive, KeyValuePair<MotiveTuning, MotiveTuning>> pair in effects.Tunings)
                if (pair.Key.Tuning == pair.Value.Value) pair.Key.Tuning = pair.Value.Key;
            effects.Tunings.Clear();
        }

        internal static float ResearchFactor(Sim sim)
        {
            return Has(sim, Blessing.Inspiration) ? 1f + BlessingRules.ResearchBonus : 1f;
        }

        internal static bool Resists(Sim caster, Sim target, SpellEntry spell)
        {
            if (caster == target || spell == null || spell.Tier >= CastingRules.Legendary || !Has(target, Blessing.Protection)) return false;
            if (spell.Category != SpellCategory.Curse && Array.IndexOf(HostileSpells, spell.Id) < 0) return false;
            if (!RandomUtil.RandomChance(BlessingRules.ResistChance)) return false;
            WishFeedback.Show(caster, target, "Arcana.Genie.Blessing.Protection.Resisted", target.SimDescription.FirstName);
            return true;
        }

        internal static bool ResistsAbility(Sim caster, Sim target, GenieAbility ability)
        {
            if (caster == target || target == null || ability == null || (ability.Id != "genie_ensorcel" && ability.Id != "genie_banish")) return false;
            if (!Has(target, Blessing.Protection) || !RandomUtil.RandomChance(BlessingRules.ResistChance)) return false;
            WishFeedback.Show(caster, target, "Arcana.Genie.Blessing.Protection.Resisted", target.SimDescription.FirstName);
            return true;
        }

        private static ListenerAction OnPaid(Event args)
        {
            try
            {
                GotPaidEvent pay = args as GotPaidEvent;
                Sim sim = args.Actor as Sim;
                if (pay == null || sim == null || sim.Household == null || !BlessingRules.EarnedIncome(pay.TypeOfPay) || !Has(sim, Blessing.Fortune))
                    return ListenerAction.Keep;
                int bonus = BlessingRules.Bonus((int)pay.Amount);
                if (bonus > 0) sim.Household.ModifyFamilyFunds(bonus);
            }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Applying Blessing of Fortune", error); }
            return ListenerAction.Keep;
        }

        private static ListenerAction OnPainting(Event args)
        {
            try
            {
                Sim sim = args.Actor as Sim;
                EaselCanvas canvas = args.TargetObject as EaselCanvas;
                if (canvas != null && Has(sim, Blessing.Inspiration)) PaintingBlessing.Improve(sim, canvas);
            }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Applying the Blessing of Inspiration to a painting", error); }
            return ListenerAction.Keep;
        }

        private static ListenerAction OnBuff(Event args)
        {
            try
            {
                Sim sim = args.Actor as Sim;
                Effects effects;
                if (sim == null || sim.SimDescription == null || !active.TryGetValue(sim.SimDescription.SimDescriptionId, out effects))
                    return ListenerAction.Keep;
                HasGuidEvent<BuffNames> added = args as HasGuidEvent<BuffNames>;
                BuffInstance incoming = added == null ? null : added.HasGuidObject as BuffInstance;
                if (incoming == null) return ListenerAction.Keep;
                PendingBuff pending = new PendingBuff();
                pending.Guid = incoming.Guid;
                pending.Prior = sim.BuffManager.GetElement(incoming.Guid);
                pending.Before = pending.Prior == null ? 0f : pending.Prior.TimeoutCount;
                pending.Stamp = SimClock.CurrentTicks;
                effects.Pending.Add(pending);
            }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Applying blessing moodlet durations", error); }
            return ListenerAction.Keep;
        }

        private static void SettleDurations(Sim sim, Effects effects)
        {
            List<BuffNames> settled = new List<BuffNames>();
            foreach (PendingBuff pending in effects.Pending)
            {
                BuffInstance live = sim.BuffManager.GetElement(pending.Guid);
                if (settled.Contains(pending.Guid) || live == null || live.TimeoutCount <= 0f) continue;
                settled.Add(pending.Guid);
                float factor = DurationFactor(sim, live);
                if (factor >= 1f) continue;
                float elapsed = SimClock.ConvertFromTicks(SimClock.CurrentTicks - pending.Stamp, TimeUnit.Minutes);
                float shortened = BlessingRules.Shortened(pending.Before, live.TimeoutCount + elapsed, pending.Prior != live, factor);
                live.TimeoutCount = Math.Max(1f, shortened - elapsed);
            }
            effects.Pending.Clear();
        }

        private static float DurationFactor(Sim sim, BuffInstance buff)
        {
            if (buff.Guid == BuffNames.Sore) return Has(sim, Blessing.Vitality) ? 0.5f : 1f;
            if (buff.EffectValue >= 0 || buff.Guid == MagicRecovery.FizzleBuff) return 1f;
            Origin origin = buff.BuffOrigin;
            if (Array.IndexOf(SocialOrigins, origin) >= 0 && Has(sim, Blessing.Harmony)) return BlessingRules.SocialMoodletDuration;
            if (Array.IndexOf(NativeMagicOrigins, origin) >= 0 && Has(sim, Blessing.Protection)) return BlessingRules.MagicMoodletDuration;
            return 1f;
        }

        internal static object ShieldSpell(Sim caster, Sim target, SpellEntry spell)
        {
            if (spell == null || !BlessingRules.ShieldsSpell(spell.Tier, caster == target) || !Has(target, Blessing.Protection)) return null;
            Effects effects;
            if (active.TryGetValue(target.SimDescription.SimDescriptionId, out effects)) SettleDurations(target, effects);
            SpellShield shield = new SpellShield();
            foreach (BuffInstance buff in target.BuffManager.Buffs)
                shield.Before[buff.Guid] = new KeyValuePair<BuffInstance, float>(buff, buff.TimeoutCount);
            return shield;
        }

        internal static void ShortenSpell(object token, Sim target)
        {
            SpellShield shield = token as SpellShield;
            if (shield == null) return;
            List<BuffNames> handled = new List<BuffNames>();
            foreach (BuffInstance buff in new List<BuffInstance>(target.BuffManager.Buffs))
            {
                if (buff.EffectValue >= 0 || buff.TimeoutCount <= 0f || buff.Guid == MagicRecovery.FizzleBuff) continue;
                KeyValuePair<BuffInstance, float> before;
                bool known = shield.Before.TryGetValue(buff.Guid, out before);
                bool fresh = !known || before.Key != buff;
                if (!fresh && buff.TimeoutCount <= before.Value) continue;
                buff.TimeoutCount = BlessingRules.Shortened(known ? before.Value : 0f, buff.TimeoutCount, fresh, BlessingRules.MagicMoodletDuration);
                handled.Add(buff.Guid);
            }
            Effects effects;
            if (handled.Count > 0 && active.TryGetValue(target.SimDescription.SimDescriptionId, out effects))
                effects.Pending.RemoveAll(delegate(PendingBuff pending) { return handled.Contains(pending.Guid); });
        }
    }

    internal static class DesireScores
    {
        private static readonly TraitNames[][] Traits =
        {
            new TraitNames[] { TraitNames.Frugal, TraitNames.Kleptomaniac, TraitNames.Mooch, TraitNames.Ambitious, TraitNames.Snob, TraitNames.Workaholic },
            new TraitNames[] { TraitNames.Athletic, TraitNames.CouchPotato, TraitNames.Daredevil, TraitNames.Excitable, TraitNames.PartyAnimal },
            new TraitNames[] { TraitNames.Artistic, TraitNames.Virtuoso, TraitNames.Genius, TraitNames.Perfectionist, TraitNames.NaturalCook,
                TraitNames.Handy, TraitNames.ComputerWhiz, TraitNames.Disciplined },
            new TraitNames[] { TraitNames.Friendly, TraitNames.Flirty, TraitNames.HopelessRomantic, TraitNames.Loner, TraitNames.Shy,
                TraitNames.SociallyAwkward, TraitNames.Charismatic, TraitNames.GoodSenseOfHumor },
            new TraitNames[] { TraitNames.Coward, TraitNames.Unlucky, TraitNames.Clumsy, TraitNames.Neurotic, TraitNames.Hydrophobic }
        };
        private const float LowNeed = -40f;
        private const int LowFunds = 2000;

        internal static Blessing Pick(Sim sim)
        {
            float[] scores = Score(sim);
            float total = 0f;
            foreach (float score in scores) total += score;
            float roll = RandomUtil.GetFloat(total);
            for (int index = 0; index < scores.Length; index++)
            {
                if (roll < scores[index]) return (Blessing)index;
                roll -= scores[index];
            }
            return Blessing.Harmony;
        }

        internal static float[] Score(Sim sim)
        {
            float[] scores = { 1f, 1f, 1f, 1f, 1f };
            if (sim.TraitManager != null)
            {
                for (int index = 0; index < Traits.Length; index++)
                    foreach (TraitNames trait in Traits[index])
                        if (sim.TraitManager.HasElement(trait)) scores[index] += 2f;
            }
            if (sim.Motives != null)
            {
                if (Low(sim, CommodityKind.Energy)) scores[(int)Blessing.Vitality] += 2f;
                if (Low(sim, CommodityKind.Social)) scores[(int)Blessing.Harmony] += 2f;
                if (Low(sim, CommodityKind.Fun)) scores[(int)Blessing.Inspiration] += 1f;
            }
            Occupation career = sim.SimDescription.CareerManager == null ? null : sim.SimDescription.CareerManager.Occupation;
            if (career == null && sim.SimDescription.YoungAdultOrAbove) scores[(int)Blessing.Fortune] += 2f;
            else if (career != null && career.Level <= 3) scores[(int)Blessing.Inspiration] += 1f;
            if (sim.Household != null && sim.Household.FamilyFunds < LowFunds) scores[(int)Blessing.Fortune] += 2f;
            if (sim.BuffManager != null && (sim.BuffManager.HasElement(BuffNames.FeelingUnlucky) || sim.BuffManager.HasElement(WishBuffs.GoneWrong)))
                scores[(int)Blessing.Protection] += 2f;
            if (HasPromisedWish(sim)) scores[(int)Blessing.Inspiration] += 1f;
            return scores;
        }

        private static bool Low(Sim sim, CommodityKind need)
        {
            return sim.Motives.HasMotive(need) && sim.Motives.GetValue(need) < LowNeed;
        }

        private static bool HasPromisedWish(Sim sim)
        {
            DreamsAndPromisesManager manager = sim.DreamsAndPromisesManager;
            if (manager == null) return false;
            foreach (ActiveNodeBase node in manager.ActiveNodes)
            {
                ActiveDreamNode dream = node as ActiveDreamNode;
                if (dream != null && dream.IsPromised && !dream.IsComplete) return true;
            }
            return false;
        }
    }

    internal static class HeartsDesireLedger
    {
#pragma warning disable 169, 649
        [Persistable]
        private sealed class Request
        {
            internal SimDescription Genie;
            internal ActiveDreamNode Desire;
            internal long Expires;
        }
#pragma warning restore 169, 649

        [PersistableStatic] private static Dictionary<ulong, Request> requests;

        internal static void Migrate()
        {
            if (requests == null) return;
            long cooldown = SimClock.ConvertToTicks(BlessingRules.DesireCooldownDays * 24f, TimeUnit.Hours);
            foreach (KeyValuePair<ulong, Request> pair in requests)
            {
                SimDescription sim = pair.Value == null ? null : SimDescription.Find(pair.Key);
                WishRecord record = sim == null || pair.Value.Expires <= SimClock.CurrentTicks ? null : WishState.Read(sim, true);
                if (record != null) record.DesireAsked = Math.Max(record.DesireAsked, pair.Value.Expires - cooldown);
            }
            requests = null;
        }

        internal static void ReconcileWorld(bool transitioning) { WorldStateOwnership.Reconcile("desires", ref requests, transitioning); }

        internal static void Clear()
        {
            requests = null;
        }
    }

    [Persistable]
    public abstract class GenieSocial : SocialInteraction
    {
        public override Sims3.SimIFace.ThumbnailKey GetIconKey() { return OccultActionIcons.Thumbnail(Actor); }

        [Persistable(false)] protected StateMachineClient Exchange;

        protected abstract bool Allowed();
        protected abstract bool Perform();
        protected abstract string ReplyName { get; }

        public override void Cleanup()
        {
            try
            {
                if (Exchange != null) Exchange.Dispose();
                Exchange = null;
            }
            finally { base.Cleanup(); }
        }

        protected override bool Run()
        {
            if (!Allowed() || !SafeToSync()) return false;
            if (!BeginSocialInteraction(new SocialInteractionB.Definition(null, ReplyName, false), true, false)) return false;
            bool done = false;
            StandardEntry();
            BeginCommodityUpdates();
            try
            {
                if (Allowed() && !Actor.HasExitReason(ExitReason.Default)) done = Perform();
                return done;
            }
            finally
            {
                EndCommodityUpdates(done);
                FinishLinkedInteraction(true);
                StandardExit();
                WaitForSyncComplete();
            }
        }

        protected bool Interrupted
        {
            get { return Actor.HasExitReason(ExitReason.Default) || Target.HasExitReason(ExitReason.Default); }
        }
    }

    [Persistable]
    public sealed class GenieBlessing : GenieSocial
    {
        public static readonly InteractionDefinition[] Singletons =
        {
            new Definition(Blessing.Fortune), new Definition(Blessing.Vitality), new Definition(Blessing.Inspiration),
            new Definition(Blessing.Harmony), new Definition(Blessing.Protection)
        };

        private Blessing Kind
        {
            get { Definition definition = InteractionDefinition as Definition; return definition == null ? Blessing.Fortune : definition.Kind; }
        }

        protected override string ReplyName
        {
            get { return GenieBlessings.Name(Kind); }
        }

        protected override bool Allowed()
        {
            return InteractionDefinition is Definition && GenieBlessings.Unlocked(Actor) && GenieBlessings.CanReceive(Actor, Target) &&
                GenieBlessings.CanBless(Target) && GenieBlessings.Affordable(Actor);
        }

        protected override bool Perform()
        {
            Exchange = BlessingPresentation.Play(Actor, Target);
            if (Exchange == null) Actor.PlaySoloAnimation("a_genie_clap_x", true, ProductVersion.EP6);
            return !Interrupted && GenieBlessings.Grant(Actor, Target, Kind);
        }

        [Persistable, DoesntRequireTuning]
        public sealed class Definition : InteractionDefinition<Sim, Sim, GenieBlessing>, Sims3.Gameplay.Interactions.IHasTraitIcon, Sims3.Gameplay.Interactions.IHasMenuPathIcon
        {
            public Sims3.SimIFace.ResourceKey GetTraitIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }
            public Sims3.SimIFace.ResourceKey GetPathIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }

            internal Blessing Kind;

            public Definition() { }

            internal Definition(Blessing kind)
            {
                Kind = kind;
            }

            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair)
            {
                return GenieBlessings.Name(Kind);
            }

            public override string[] GetPath(bool female)
            {
                return new[] { GenieMenu.Root(female), JournalText.Get("Arcana.Genie.Blessing.Menu") };
            }

            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                if (autonomous || !GenieBlessings.Unlocked(actor) || !GenieBlessings.CanReceive(actor, target)) return false;
                if (!GenieBlessings.CanBless(target))
                {
                    tooltip = delegate { return JournalText.Get("Arcana.Genie.Blessing.Cooldown"); };
                    return false;
                }
                if (GenieBlessings.Affordable(actor)) return true;
                tooltip = GenieMenu.SilentUnavailable;
                return false;
            }
        }
    }

    [Persistable]
    public sealed class HeartsDesire : GenieSocial
    {
        public static readonly InteractionDefinition Singleton = new Definition();

        protected override string ReplyName
        {
            get { return JournalText.Get("Arcana.Genie.HeartsDesire.Ask"); }
        }

        protected override bool Allowed()
        {
            return GenieBlessings.Unlocked(Actor) && GenieBlessings.CanReceive(Actor, Target) && GenieBlessings.CanReveal(Target);
        }

        protected override bool Perform()
        {
            Exchange = QuestionSocial.Play(Actor, Target);
            return Exchange != null && !Interrupted && GenieBlessings.Reveal(Actor, Target);
        }

        [DoesntRequireTuning]
        public sealed class Definition : InteractionDefinition<Sim, Sim, HeartsDesire>, Sims3.Gameplay.Interactions.IHasTraitIcon, Sims3.Gameplay.Interactions.IHasMenuPathIcon
        {
            public Sims3.SimIFace.ResourceKey GetTraitIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }
            public Sims3.SimIFace.ResourceKey GetPathIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }

            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair)
            {
                return JournalText.Get("Arcana.Genie.HeartsDesire.Ask");
            }

            public override string[] GetPath(bool female)
            {
                return new[] { GenieMenu.Root(female) };
            }

            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                if (autonomous || !GenieBlessings.Unlocked(actor) || !GenieBlessings.CanReceive(actor, target)) return false;
                if (GenieBlessings.CanReveal(target)) return true;
                tooltip = delegate { return JournalText.Get("Arcana.Genie.HeartsDesire.Waiting"); };
                return false;
            }
        }
    }

    internal static class BlessingPresentation
    {
        internal static StateMachineClient Play(Sim genie, Sim recipient)
        {
            StateMachineClient wish = StateMachineClient.Acquire(genie, "MakeWish", AnimationPriority.kAPDefault);
            if (wish == null) return null;
            wish.SetActor("x", recipient);
            wish.SetActor("y", genie);
            wish.EnterState("x", "Enter");
            wish.EnterState("y", "Enter");
            wish.SetParameter("WishType", GenieWishTypes.Happiness);
            wish.RequestState("x", "Exit");
            return wish;
        }
    }

    internal static class QuestionSocial
    {
        private static readonly string[] Actions = { "Get To Know", "Ask About Day", "Chat" };

        internal static StateMachineClient Play(Sim actor, Sim target)
        {
            ActionData action;
            SocialRuleRHS rule;
            if (!Find(out action, out rule)) return null;
            string graph = action.GetJazzGraph(actor, target);
            if (string.IsNullOrEmpty(graph)) return null;
            bool settle = actor.SocialComponent.GoToStance(target.SocialComponent.Stance != action.StartStanceY, action.StartStanceX);
            target.SocialComponent.GoToStance(false, action.StartStanceY);
            if (settle) Simulator.Sleep(6);
            StateMachineClient talk = StateMachineClient.Acquire(Simulator.CurrentTask, graph);
            if (talk == null) return null;
            talk.SetProductVersion(action.ProductVersion);
            talk.SetActor("x", actor);
            talk.SetActor("y", target);
            talk.SetParameter("isXMermaid", actor.SimDescription.IsMatureMermaid);
            talk.SetParameter("isYMermaid", target.SimDescription.IsMatureMermaid);
            talk.SetParameter("StartStanceX", action.StartStanceX);
            talk.SetParameter("StartStanceY", action.StartStanceY);
            talk.EnterState("x", "Enter");
            talk.EnterState("y", "Enter");
            talk.SetParameter("AnimX", rule.AnimX);
            talk.SetParameter("AnimY", rule.AnimY);
            talk.RequestState(false, "x", rule.JazzState);
            talk.RequestState(true, "y", rule.JazzState);
            actor.SocialComponent.SetStance(rule.EndStanceX);
            target.SocialComponent.SetStance(rule.EndStanceY);
            return talk;
        }

        private static bool Find(out ActionData action, out SocialRuleRHS rule)
        {
            foreach (string key in Actions)
            {
                action = ActionData.Get(key);
                rule = action == null ? null : SocialRuleRHS.Get(key, CommodityTypes.Friendly);
                if (rule != null && !rule.UseGenericPetReject && !string.IsNullOrEmpty(rule.JazzState) &&
                    !string.IsNullOrEmpty(rule.AnimX) && !string.IsNullOrEmpty(rule.AnimY)) return true;
            }
            action = null;
            rule = null;
            return false;
        }
    }

    internal sealed class GenieAbility
    {
        internal readonly string Id;
        internal readonly string NativeClass;
        internal readonly Rank Rank;
        internal readonly float Cost;
        internal readonly int Tier;
        internal readonly string NameKey;
        internal readonly string DescriptionKey;

        internal GenieAbility(string id, string nativeClass, Rank rank, float cost, int tier, string nameKey, string descriptionKey)
        {
            Id = id;
            NativeClass = nativeClass;
            Rank = rank;
            Cost = cost;
            Tier = tier;
            NameKey = nameKey;
            DescriptionKey = descriptionKey;
        }

        internal bool CanFail { get { return Tier >= 0; } }

        internal float CostFor(CastingRules rules)
        {
            float cost = Cost * rules.AbilityCostFactor;
            if (rules.DomesticDjinn && Rank <= Rank.Apprentice) cost *= 1f - CastingRules.DomesticDjinnDiscount;
            if (rules.SilkenCommand && Id == "genie_ensorcel") cost *= 1f - CastingRules.SilkenEnsorcelDiscount;
            if (rules.FinePrint && CanFail) cost *= CastingRules.FinePrintCost;
            return cost;
        }
    }

    internal static class GenieAbilities
    {
        private const BindingFlags StaticFields = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        internal static readonly GenieAbility[] All =
        {
            new GenieAbility("genie_clean_sim", "CleanSim", Rank.Novice, 10f, 0, "Arcana.Ability.genie_clean_sim.Name", "Arcana.Ability.genie_clean_sim.Description"),
            new GenieAbility("genie_meal", "SummonFood", Rank.Apprentice, 20f, 1, "Arcana.Ability.genie_meal.Name", "Arcana.Ability.genie_meal.Description"),
            new GenieAbility("genie_enchant_home", "EnchantHouse", Rank.Adept, 30f, 1, "Arcana.Ability.genie_enchant_home.Name", "Arcana.Ability.genie_enchant_home.Description"),
            new GenieAbility("genie_banish", "RemoveSim", Rank.Adept, 40f, 2, "Arcana.Ability.genie_banish.Name", "Arcana.Ability.genie_banish.Description"),
            new GenieAbility("genie_ensorcel", "EnsorcelInteraction", Rank.Master, 80f, 3, "Arcana.Ability.genie_ensorcel.Name", "Arcana.Ability.genie_ensorcel.Description"),
            new GenieAbility("genie_release", "ReleaseSim", Rank.Master, 0f, -1, "Arcana.Ability.genie_release.Name", "Arcana.Ability.genie_release.Description")
        };

        internal static List<KeyValuePair<FieldInfo, InteractionDefinition>> Singletons()
        {
            List<KeyValuePair<FieldInfo, InteractionDefinition>> result = new List<KeyValuePair<FieldInfo, InteractionDefinition>>();
            foreach (GenieAbility ability in All)
            {
                Type type = typeof(OccultGenie).GetNestedType(ability.NativeClass, BindingFlags.Public | BindingFlags.NonPublic);
                FieldInfo singleton = type == null ? null : type.GetField("Singleton", StaticFields);
                if (singleton == null) throw new InvalidOperationException("Missing native Genie ability singleton: " + ability.NativeClass);
                result.Add(new KeyValuePair<FieldInfo, InteractionDefinition>(singleton, (InteractionDefinition)singleton.GetValue(null)));
            }
            return result;
        }

        internal static GenieAbility For(InteractionDefinition native)
        {
            Type owner = native == null ? null : native.GetType().DeclaringType;
            if (owner == null || owner.DeclaringType != typeof(OccultGenie)) return null;
            foreach (GenieAbility ability in All)
            {
                if (ability.NativeClass == owner.Name) return ability;
            }
            return null;
        }

        internal static InteractionDefinition Wrap(InteractionDefinition native)
        {
            if (native is ISoloInteractionDefinition) return new SoloGenieAbilityDefinition(native);
            return new GenieAbilityDefinition(native);
        }

        internal static bool IsGenie(Sim actor)
        {
            CasterKind kind;
            return MagicLifecycle.CastingInstalled && MagicCasters.TryKind(actor, out kind) && kind == CasterKind.Genie;
        }

        internal static InteractionTestResult Test(InteractionDefinition native, GenieAbility ability, ref InteractionInstanceParameters parameters,
            ref GreyedOutTooltipCallback tooltip)
        {
            if (native == null || parameters.Actor == null || parameters.Target == null) return InteractionTestResult.Def_TestFailed;
            Sim actor = parameters.Actor as Sim;
            InteractionInstanceParameters original = NativeWrapperPairs.Rebind(ref parameters, native,
                new InteractionObjectPair(native, parameters.Target).Tuning, false);
            if (!IsGenie(actor)) return native.Test(ref original, ref tooltip);
            CastingRules rules = MagicCasters.ReadRules(actor);
            if (rules.Rank < ability.Rank && !rules.AllPerks) return InteractionTestResult.Def_TestFailed;
            if (rules.Suppressed || MagicSuppression.Blocks(actor, parameters.Target as GameObject))
            {
                tooltip = InteractionInstance.CreateTooltipCallback(JournalText.Get("Arcana.Fairy.Cast.Suppressed"));
                return InteractionTestResult.Def_TestFailed;
            }
            if (MagicCasters.AvailablePower(actor, rules) + 0.005f < ability.CostFor(rules))
            {
                tooltip = GenieMenu.SilentUnavailable;
                return InteractionTestResult.Def_TestFailed;
            }
            GeniePower.RefillNativePoints(actor);
            return native.Test(ref original, ref tooltip);
        }

        internal static InteractionInstance Create(InteractionDefinition native, ref InteractionInstanceParameters parameters)
        {
            if (native == null || parameters.Target == null || parameters.Actor == null) return null;
            InteractionDefinition implementation = IsGenie(parameters.Actor as Sim) ? new GenieAbilityCast.Definition(native) : native;
            InteractionTuning tuning = parameters.InteractionObjectPair == null ? null : parameters.InteractionObjectPair.Tuning;
            if (tuning == null) tuning = new InteractionObjectPair(native, parameters.Target).Tuning;
            InteractionInstanceParameters copy = NativeWrapperPairs.Rebind(ref parameters, implementation, tuning, true);
            return implementation.CreateInstanceFromParameters(ref copy);
        }
    }

    [Persistable]
    internal class GenieAbilityDefinition : InteractionDefinition, IHasTraitIcon, IHasMenuPathIcon
    {
        public ResourceKey GetTraitIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }
        public ResourceKey GetPathIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }
        internal InteractionDefinition Native;
        internal GenieAbilityDefinition(InteractionDefinition native) { Native = native; }
        internal GenieAbility Ability { get { return GenieAbilities.For(Native); } }
        public string[] GetPath(bool female) { return Native == null ? new string[0] : Native.GetPath(female); }
        public string GetInteractionName(IActor actor, IGameObject target, InteractionObjectPair pair)
        { return NativeWrapperPairs.Name(Native, actor, target); }
        public string GetInteractionName(ref InteractionInstanceParameters parameters)
        { return NativeWrapperPairs.Name(Native, ref parameters); }
        public InteractionTestResult Test(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback tooltip)
        {
            GenieAbility ability = Ability;
            if (ability == null) return InteractionTestResult.Def_TestFailed;
            return GenieAbilities.Test(Native, ability, ref parameters, ref tooltip);
        }
        public void AddInteractions(InteractionObjectPair pair, IActor actor, List<InteractionObjectPair> results)
        {
            List<InteractionObjectPair> expanded = new List<InteractionObjectPair>();
            if (Native == null) return;
            Native.AddInteractions(new InteractionObjectPair(Native, pair.Target), actor, expanded);
            foreach (InteractionObjectPair item in expanded)
            {
                InteractionDefinition expandedNative = item.InteractionDefinition;
                InteractionDefinition wrapped = GenieAbilities.For(expandedNative) == null ? expandedNative : GenieAbilities.Wrap(expandedNative);
                results.Add(new KnowledgePair(wrapped, item.Target, item.Tuning));
            }
        }
        public InteractionInstance CreateInstanceFromParameters(ref InteractionInstanceParameters parameters)
        { return GenieAbilities.Create(Native, ref parameters); }
        public InteractionInstance CreateInstance(IGameObject target, IActor actor, InteractionPriority priority, bool autonomous, bool cancellable)
        { return NativeWrapperPairs.Create(this, Native, target, actor, priority, autonomous, cancellable); }
        public InteractionInstance CreateInstanceWithCallbacks(IGameObject target, IActor actor, InteractionPriority priority, bool autonomous,
            bool cancellable, Callback started, Callback completed, Callback failed)
        {
            if (Native == null || target == null || actor == null) return null;
            if (!GenieAbilities.IsGenie(actor as Sim))
                return Native.CreateInstanceWithCallbacks(target, actor, priority, autonomous, cancellable, started, completed, failed);
            GenieAbilityCast.Definition cast = new GenieAbilityCast.Definition(Native);
            return NativeWrapperPairs.WithCallbacks(cast, target, actor, priority, autonomous, cancellable,
                new InteractionObjectPair(Native, target).Tuning, started, completed, failed);
        }
        public void PopulatePieMenuPicker(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> tabs,
            out List<ObjectPicker.HeaderInfo> headers, out int selectable)
        { NativeWrapperPairs.PopulatePicker(Native, ref parameters, out tabs, out headers, out selectable); }
        public MenuItem.ObjectPickerTitleDelegate GetPickerTitleDelegate() { return Native == null ? null : Native.GetPickerTitleDelegate(); }
    }

    [Persistable]
    internal sealed class SoloGenieAbilityDefinition : GenieAbilityDefinition, ISoloInteractionDefinition
    {
        internal SoloGenieAbilityDefinition(InteractionDefinition native) : base(native) { }
    }

    public class GenieAbilityCast : InteractionGameObjectHit<Sim, GameObject>
    {
        internal InteractionInstance Running;

        protected override bool Run()
        {
            Definition definition = InteractionDefinition as Definition;
            GenieAbility ability = definition == null ? null : GenieAbilities.For(definition.Native);
            if (ability == null || !GenieAbilities.IsGenie(Actor)) return false;
            CastingRules rules = MagicCasters.ReadRules(Actor);
            if (rules.Rank < ability.Rank && !rules.AllPerks) return false;
            float cost = ability.CostFor(rules);
            // Occultist's Bane is checked before rolling or paying: a blocked ability costs nothing.
            if (rules.Suppressed || MagicSuppression.Blocks(Actor, Target))
            {
                Actor.ShowTNSIfSelectable(JournalText.Get("Arcana.Fairy.Cast.Suppressed"),
                    Sims3.UI.StyledNotification.NotificationStyle.kGameMessageNegative, Actor.ObjectId);
                if (ArcanaEvents.On) ArcanaEvents.Write("cast", "genie.blocked", 0L, "actor", ArcanaEvents.Who(Actor), "ability", ability.Id);
                return false;
            }
            if (MagicCasters.AvailablePower(Actor, rules) + 0.005f < cost) return false;
            bool succeeded = true;
            bool penalty = false;
            if (ability.CanFail)
            {
                MagicSpell spell = new MagicSpell(ability.Tier, MagicSpellKind.Spell);
                float needPenalty;
                int empty;
                CastingContext.CountNeeds(Actor, out needPenalty, out empty, null);
                float accuracy = rules.Accuracy(spell, rules.InnateAccuracy, CastingContext.EmotionPenalty(Actor), needPenalty, empty);
                succeeded = RandomUtil.RandomChance(accuracy);
                penalty = MagicCasters.ResolveBacklash(Actor, rules, spell, accuracy, true, ref succeeded);
            }
            if (!succeeded)
            {
                MagicCasters.SpendInnate(Actor, rules, cost);
                return Fizzle(rules, penalty);
            }
            GeniePower.RefillNativePoints(Actor);
            InteractionInstanceParameters original = GetInteractionParameters();
            InteractionInstanceParameters parameters = NativeWrapperPairs.Rebind(ref original, definition.Native, InteractionObjectPair.Tuning, false);
            if (GenieBlessings.ResistsAbility(Actor, Target as Sim, ability))
            {
                MagicCasters.SpendInnate(Actor, rules, cost);
                return Fizzle(rules, false);
            }
            Running = definition.Native.CreateInstanceFromParameters(ref parameters);
            if (Running == null) return false;
            Running.SelectedObjects = SelectedObjects;
            Sim patient = Target as Sim;
            try
            {
                bool ran = NativeWrapperExecution.Run(Actor, this, Running);
                if (ran && !MagicSuppression.Blocks(Actor, Target))
                {
                    MagicCasters.SpendInnate(Actor, rules, cost);
                    GeniePerks.AfterAbility(ability, Actor, patient, rules);
                }
                return ran;
            }
            finally
            {
                Running = null;
                GeniePower.RefillNativePoints(Actor);
            }
        }

        public override ThumbnailKey GetIconKey() { return OccultActionIcons.Thumbnail(Actor); }

        private bool Fizzle(CastingRules rules, bool penalty)
        {
            StandardEntry();
            Actor.PlaySoloAnimation("a_genie_clap_x", true, ProductVersion.EP6);
            StandardExit();
            if (penalty) MagicRecovery.Fizzle(Actor, rules);
            Actor.PlayReaction(ReactionTypes.Shrug, ReactionSpeed.AfterInteraction);
            return false;
        }

        public sealed class Definition : InteractionDefinition<Sim, GameObject, GenieAbilityCast>, Sims3.Gameplay.Interactions.IHasTraitIcon, Sims3.Gameplay.Interactions.IHasMenuPathIcon
        {
            public Sims3.SimIFace.ResourceKey GetTraitIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }
            public Sims3.SimIFace.ResourceKey GetPathIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }

            internal readonly InteractionDefinition Native;

            internal Definition(InteractionDefinition native)
            {
                Native = native;
            }

            protected override InteractionInstance CreateInstance(ref InteractionInstanceParameters parameters)
            {
                if (Native == null) return null;
                // Native CleanSim, RemoveSim, SummonFood and EnchantHouse implement
                // ICannotStartInPool; Ensorcel and Release do not. Keep that distinction.
                Type instanceType = Native.GetType().DeclaringType;
                if (instanceType != null && typeof(ICannotStartInPool).IsAssignableFrom(instanceType))
                {
                    InteractionInstance instance = new PoolRestrictedGenieAbilityCast();
                    instance.Init(ref parameters);
                    return instance;
                }
                return base.CreateInstance(ref parameters);
            }

            public override InteractionTestResult Test(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback tooltip)
            {
                GenieAbility ability = GenieAbilities.For(Native);
                if (ability == null) return InteractionTestResult.Def_TestFailed;
                return GenieAbilities.Test(Native, ability, ref parameters, ref tooltip);
            }

            protected override bool Test(Sim actor, GameObject target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                return true;
            }

            public override string GetInteractionName(ref InteractionInstanceParameters parameters)
            { return NativeWrapperPairs.Name(Native, ref parameters); }

            public override string[] GetPath(bool female)
            {
                return Native == null ? new string[0] : Native.GetPath(female);
            }
        }
    }

    public sealed class PoolRestrictedGenieAbilityCast : GenieAbilityCast, ICannotStartInPool { }

    public sealed class LampRetreat : Interaction<Sim, Sim>
    {
        public override Sims3.SimIFace.ThumbnailKey GetIconKey() { return OccultActionIcons.Thumbnail(Actor); }

        public static readonly InteractionDefinition Singleton = new Definition();
        [Persistable(false)] private static readonly List<LampRetreat> Active = new List<LampRetreat>();

        [Persistable(false)] private bool hidden;
        [Persistable(false)] private bool resting;
        [Persistable(false)] private readonly List<MotiveDelta> recovery = new List<MotiveDelta>();
        [Persistable(false)] private bool moodletApplied;
        private static readonly CommodityKind[] Needs =
            { CommodityKind.Energy, CommodityKind.Hygiene, CommodityKind.Hunger, CommodityKind.Bladder, CommodityKind.Fun, CommodityKind.Social };
        private static readonly float[] Gain = { 21.33f, 15f, 12f, 18f, 12f, 10f };

        internal static bool Unlocked(Sim actor, CastingRules rules)
        {
            return (rules.Rank >= Rank.Adept || rules.AllPerks) && rules.Lampbound && GeniePerks.Owns(actor.SimDescription, "PocketPalace");
        }

        internal static bool IsResting(Sim sim)
        {
            LampRetreat retreat = sim.CurrentInteraction as LampRetreat;
            return retreat != null && retreat.resting;
        }

        internal static void ReleaseAll()
        {
            foreach (LampRetreat retreat in Active.ToArray())
            {
                try { retreat.Release(false); }
                catch (System.Exception error) { JournalBootstrap.ReportOnce("Ending lamp rest", error); }
            }
        }

        internal static void Check(Sim sim, WishRecord record)
        {
            if (!record.InLamp || IsRunning(sim) || sim.InteractionQueue == null || sim.InteractionQueue.HasInteractionOfType(Singleton)) return;
            if (CanRest(sim, sim))
            {
                InteractionInstance resume = Singleton.CreateInstance(sim, sim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (resume != null && sim.InteractionQueue.AddNext(resume)) return;
            }
            record.InLamp = false;
            Show(sim, true);
        }

        private static bool IsRunning(Sim sim)
        {
            foreach (LampRetreat retreat in Active)
                if (retreat.Actor == sim) return true;
            return false;
        }

        protected override bool Run()
        {
            WishRecord record = WishState.Read(Actor.SimDescription, true);
            bool resume = record != null && record.InLamp;
            if (record == null || !CanRest(Actor, Target) || (!resume && ModelHidden(Actor)) || Actor.HasExitReason(ExitReason.Default)) return false;
            StandardEntry(false);
            try
            {
                for (int index = 0; index < Needs.Length; index++)
                    if (Actor.Motives.HasMotive(Needs[index])) recovery.Add(AddMotiveDelta(Needs[index], Gain[index]));
                if (!resume)
                {
                    Actor.PlaySoloAnimation("a_genie_clap_x", true, ProductVersion.EP6);
                    if (Actor.HasExitReason(ExitReason.Default) || !CanRest(Actor, Target)) return false;
                }
                Active.Add(this);
                hidden = true;
                record.InLamp = true;
                if (resume) Actor.SetHiddenFlags(Actor.GetHiddenFlags() | HiddenFlags.Model);
                else
                {
                    PlayDeparture(Actor);
                    Actor.FadeOut(true, false);
                    if (!hidden || Actor.HasExitReason(ExitReason.Default)) return false;
                    Actor.SetHiddenFlags(Actor.GetHiddenFlags() | HiddenFlags.Model);
                }
                moodletApplied = Actor.BuffManager.HasElement(WishBuffs.HomeSweetLamp) ||
                    Actor.BuffManager.AddElementIgnoreDelay(WishBuffs.HomeSweetLamp, 0, -1f, Origin.None);
                resting = true;
                JournalBootstrap.RefreshMeter();
                while (resting && Actor.IsSelectable && !Actor.HasBeenDestroyed && Actor.InWorld && !Actor.HasExitReason(ExitReason.Default))
                    Simulator.Sleep(30);
                return false;
            }
            finally
            {
                bool emerge = hidden && Actor != null && Actor.HasExitReason(ExitReason.UserCanceled);
                Sim actor = Actor;
                try { Release(emerge); }
                finally { StandardExit(false, false); }
                if (emerge) JournalBootstrap.RunLater(delegate { PlayEmergence(actor); });
            }
        }

        public override void Cleanup()
        {
            try { Release(false); }
            finally { base.Cleanup(); }
        }

        private void Release(bool smoke)
        {
            bool wasResting = resting;
            resting = false;
            try
            {
                foreach (MotiveDelta delta in recovery) RemoveMotiveDelta(delta);
                recovery.Clear();
                if (moodletApplied)
                {
                    moodletApplied = false;
                    if (Actor != null && Actor.BuffManager != null) Actor.BuffManager.RemoveElement(WishBuffs.HomeSweetLamp);
                }
            }
            finally
            {
                try
                {
                    if (hidden)
                    {
                        hidden = false;
                        if (Actor != null && !Actor.HasBeenDestroyed)
                        {
                            WishRecord record = WishState.Read(Actor.SimDescription, false);
                            if (record != null) record.InLamp = false;
                            Show(Actor, smoke);
                        }
                    }
                }
                finally
                {
                    Active.Remove(this);
                    if (smoke && wasResting) JournalBootstrap.RefreshMeter();
                }
            }
        }

        private static void Show(Sim sim, bool fade)
        {
            if (sim == null || sim.HasBeenDestroyed) return;
            sim.SetHiddenFlags(sim.GetHiddenFlags() & ~HiddenFlags.Model);
            sim.FadeIn(false, fade ? GameObject.kGlobalObjectFadeTime : 0f);
            if (sim.BuffManager != null) sim.BuffManager.RemoveElement(WishBuffs.HomeSweetLamp);
        }

        private static bool ModelHidden(Sim sim)
        {
            return (sim.GetHiddenFlags() & HiddenFlags.Model) != 0;
        }

        private static void PlayDeparture(Sim sim)
        {
            VisualEffect effect = VisualEffect.Create("ep6GenieTargetSimDisappear_main");
            if (effect == null) return;
            effect.ParentTo(sim, Sim.FXJoints.Spine0);
            effect.SubmitOneShotEffect(VisualEffect.TransitionType.SoftTransition);
        }

        private static void PlayEmergence(Sim sim)
        {
            if (sim == null || sim.HasBeenDestroyed || !sim.InWorld || ModelHidden(sim)) return;
            VisualEffect effect = VisualEffect.Create("ep6GenieAppearSmoke_main");
            if (effect == null) return;
            effect.SetPosAndOrient(sim.Position, Vector3.UnitX, Vector3.UnitZ);
            effect.SubmitOneShotEffect(VisualEffect.TransitionType.SoftTransition);
        }

        private static bool CanRest(Sim actor, Sim target)
        {
            return actor != null && actor == target && actor.IsSelectable && !actor.HasBeenDestroyed && actor.InWorld &&
                actor.Motives != null && actor.BuffManager != null && !actor.IsSleeping &&
                GenieAbilities.IsGenie(actor) && WishLamp.Lamp(actor) == null && Unlocked(actor, MagicCasters.ReadRules(actor));
        }

        public sealed class Definition : InteractionDefinition<Sim, Sim, LampRetreat>, Sims3.Gameplay.Interactions.IHasTraitIcon, Sims3.Gameplay.Interactions.IHasMenuPathIcon
        {
            public Sims3.SimIFace.ResourceKey GetTraitIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }
            public Sims3.SimIFace.ResourceKey GetPathIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }

            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair)
            { return JournalText.Get("Arcana.Ability.genie_lamp.Name"); }

            public override string[] GetPath(bool female)
            { return new[] { GenieMenu.Root(female) }; }

            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                if (autonomous || !CanRest(actor, target)) return false;
                WishRecord record = WishState.Read(actor.SimDescription, false);
                return !ModelHidden(actor) || record != null && record.InLamp;
            }
        }
    }

    internal static class GenieWishes
    {
        private static readonly MagicSpell WishSpell = new MagicSpell(4, MagicSpellKind.Spell);

        internal static float SuccessChance(Sim caster, CastingRules rules)
        {
            float needPenalty;
            int empty;
            CastingContext.CountNeeds(caster, out needPenalty, out empty, null);
            float accuracy = rules.Accuracy(WishSpell, rules.InnateAccuracy,
                CastingContext.EmotionPenalty(caster), needPenalty, empty);
            return WishRules.PlayerAccuracy(accuracy, rules.GenieLaw);
        }

        internal static float Cost(Sim genie, WishMode mode)
        {
            SimDescription sim = genie.SimDescription;
            return WishRules.Cost(mode, GeniePower.Get(sim), GeniePower.CapacityOf(sim));
        }

        internal static bool Allowed(Sim actor, Sim target, WishMode mode, ref GreyedOutTooltipCallback tooltip)
        {
            if (WishAging.IsReserved(actor, target))
            {
                tooltip = GenieMenu.SilentUnavailable;
                return false;
            }
            if (mode == WishMode.Lamp)
            {
                bool onCooldown;
                if (!WishLamp.Allowed(target, actor, out onCooldown))
                {
                    if (onCooldown && actor != null)
                        tooltip = InteractionInstance.CreateTooltipCallback(Sims3.Gameplay.Utilities.Localization.LocalizeString(actor.IsFemale,
                            "Gameplay/ActorSystems/OccultGenie/MakeWish:MustWaitTillTomorrow", actor));
                    return false;
                }
                return true;
            }
            if (actor == null || target == null || actor.HasBeenDestroyed || actor.SimDescription == null ||
                !GenieAbilities.IsGenie(actor) || WishLamp.Lamp(actor) != null || !WishEffects.CanReceive(target)) return false;
            CastingRules rules = MagicCasters.ReadRules(actor);
            if (rules.Rank < Rank.HighWitch && !rules.AllPerks) return false;
            switch (mode)
            {
                case WishMode.Own:
                    if (!rules.Counterattack || actor != target) return false;
                    break;
                case WishMode.Other:
                    if (actor == target || !rules.GenieLaw) return false;
                    break;
                default:
                    return false;
            }
            GenieMagicSkill skill = GeniePower.Read(actor.SimDescription, false);
            if (CanPay(mode, rules, skill)) return true;
            tooltip = GenieMenu.SilentUnavailable;
            return false;
        }

        internal static bool CanPay(WishMode mode, CastingRules rules, GenieMagicSkill skill)
        {
            if (skill == null) return false;
            return ResolveMode(mode, rules, skill) == WishMode.Guaranteed ||
                WishRules.OrdinaryAvailable(skill.Power, skill.Capacity, skill.IsExhausted);
        }

        private static WishMode ResolveMode(WishMode mode, CastingRules rules, GenieMagicSkill skill)
        { return WishRules.ResolveMode(mode, skill.Power, rules.LawOfTheLamp, skill.GuaranteeReady, SimClock.CurrentTicks); }

        internal static bool Grant(Sim actor, Sim target, WishKind kind, WishMode mode, WishSelection selection,
            GenieLamp reservedLamp, WishCommitSignal markCommitted)
        {
            GreyedOutTooltipCallback tooltip = null;
            if (!Allowed(actor, target, mode, ref tooltip)) return false;
            Sim genie = mode == WishMode.Lamp ? target : actor;
            Sim wisher = mode == WishMode.Lamp ? actor : target;
            if (mode == WishMode.Lamp && (reservedLamp == null || reservedLamp != WishLamp.Lamp(genie))) return false;
            if (selection == null || !WishEffects.Eligible(genie, wisher, kind, mode, selection)) return false;

            GenieMagicSkill skill = mode == WishMode.Lamp ? null : GeniePower.Read(genie.SimDescription, false);
            CastingRules rules = mode == WishMode.Lamp ? default(CastingRules) : MagicCasters.ReadRules(genie);
            if (skill != null) mode = ResolveMode(mode, rules, skill);
            bool succeeded = WishRules.RequiredSuccess(mode);
            if (mode == WishMode.Other)
            {
                succeeded = WishRules.OrdinarySucceeds(SuccessChance(genie, rules), RandomUtil.GetFloat(100f));
            }
            else if (mode == WishMode.Lamp)
            {
                Relationship relationship = Relationship.Get(wisher, genie, false);
                float liking = relationship == null || relationship.LTR == null ? 0f : relationship.LTR.Liking;
                int mood = wisher.MoodManager == null ? 0 : wisher.MoodManager.MoodValue;
                succeeded = RandomUtil.RandomChance(WishRules.NpcAccuracy(liking, mood));
            }

            SimDescription selectedPerson = selection.Lover == null ? selection.Dead : selection.Lover.SimDescription;
            string person = selectedPerson == null ? string.Empty : selectedPerson.FirstName;
            int before = wisher.Household == null ? 0 : wisher.Household.FamilyFunds;
            bool scandal = kind == WishKind.Fame && wisher.CelebrityManager.Level > 0;
            if (succeeded && kind == WishKind.Youth)
            {
                return WishAging.QueueYouth(actor, genie, wisher, mode, reservedLamp);
            }
            WishCommit commit = new WishCommit(delegate
            {
                markCommitted();
                Pay(actor, genie, wisher, kind, mode, reservedLamp, skill, succeeded);
            });
            try
            {
                if (!WishEffects.Apply(genie, wisher, kind, succeeded, selection, commit) && !commit.Applied)
                    SpellKnowledge.Notify(actor, "Arcana.Genie.Wishes.Unavailable");
                return commit.Applied;
            }
            finally
            {
                if (commit.Applied)
                    AfterCommit(actor, genie, wisher, kind, mode, skill, succeeded, scandal, person,
                        kind == WishKind.MoreWishes && reservedLamp != null ? reservedLamp.mRemainingWishes :
                        wisher.Household == null ? 0 : wisher.Household.FamilyFunds - before);
            }
        }

        internal static void Pay(Sim actor, Sim genie, Sim wisher, WishKind kind, WishMode mode, GenieLamp lamp,
            GenieMagicSkill skill, bool succeeded)
        {
            if (mode == WishMode.Lamp)
            {
                WishLamp.Commit(lamp, genie, wisher, kind, succeeded);
                return;
            }
            skill.Power = 0f;
            if (mode == WishMode.Guaranteed) skill.GuaranteeReady = WishState.After(WishRules.GuaranteeHours);
            else skill.ExhaustEnds = WishState.After(CastingRules.ExhaustionDays * 24f);
        }

        internal static void AfterCommit(Sim actor, Sim genie, Sim wisher, WishKind kind, WishMode mode,
            GenieMagicSkill skill, bool succeeded, bool scandal, string person, int amount)
        {
            try
            {
                if (skill != null)
                {
                    WishBuffs.SyncExhaustion(genie, skill);
                    JournalBootstrap.RefreshMeter();
                }
                if (mode != WishMode.Lamp) JournalSounds.Play("sting_make_wish");
                WishFeedback.Result(actor, wisher, kind, succeeded, scandal, person, amount);
            }
            finally
            {
                if (mode == WishMode.Own) WishFate.Apply(genie, WishFate.Select(RandomUtil.GetFloat(100f)));
            }
        }

        internal static void GiveMoodlet(Sim sim, BuffNames buff, float hours)
        {
            if (sim == null || sim.BuffManager == null) return;
            BuffInstance applied = sim.BuffManager.GetElement(buff);
            if (applied == null && LuckMoodlet.Covers(buff))
            {
                LuckMoodlet.Add(sim, buff, hours * 60f, Origin.FromGenie);
                return;
            }
            sim.BuffManager.AddElement(buff, Origin.FromGenie);
            applied = sim.BuffManager.GetElement(buff);
            if (applied != null) applied.TimeoutCount = hours * 60f;
        }
    }

    [Persistable]
    public sealed class GrantWish : Interaction<Sim, Sim>
    {
        public override Sims3.SimIFace.ThumbnailKey GetIconKey() { return OccultActionIcons.Thumbnail(Actor); }

        public static readonly InteractionDefinition[] Singletons =
        {
            new Definition(WishMode.Other), new Definition(WishMode.Own)
        };
        public static readonly InteractionDefinition LampSingleton = new Definition(WishMode.Lamp);
        private bool committed;

        protected override bool Run()
        {
            Definition definition = InteractionDefinition as Definition;
            if (definition == null || !definition.UsePicker || !WishRules.IsMenuMode(definition.Mode) || committed) return false;
            GreyedOutTooltipCallback tooltip = null;
            if (!GenieWishes.Allowed(Actor, Target, definition.Mode, ref tooltip)) return false;
            Sim genie = definition.Mode == WishMode.Lamp ? Target : Actor;
            Sim wisher = definition.Mode == WishMode.Lamp ? Actor : Target;
            using (WishReservation reservation = WishReservation.TryAcquire(genie.SimDescription.SimDescriptionId, wisher.SimDescription.SimDescriptionId))
            {
                if (reservation == null) return false;
                return RunReserved(definition.Mode, genie, wisher);
            }
        }

        private bool RunReserved(WishMode mode, Sim genie, Sim wisher)
        {
            GenieLamp lamp = mode == WishMode.Lamp ? WishLamp.Lamp(genie) : null;
            GenieWishChoice choice = GenieWishDialog.Show(genie, wisher, mode);
            if (choice == null || choice.IsDisabled()) return false;
            WishKind kind = choice.Kind;
            if (!WishEffects.Eligible(genie, wisher, kind, mode, null)) return false;
            WishSelection selection = WishEffects.Select(wisher, kind);
            if (selection == null || Actor.HasExitReason(ExitReason.Default)) return false;
            bool entry = false;
            bool synced = false;
            bool updates = false;
            WishParticipant participant = null;
            Sims3.Gameplay.Gameflow.Singleton.DisableSave(this, "Gameplay/ActorSystems/OccultGenie/MakeWish:InteractionName");
            try
            {
                if (Actor != Target)
                {
                    participant = WishParticipant.Singleton.CreateInstance(Actor, Target, GetPriority(), Autonomous, CancellableByPlayer) as WishParticipant;
                    if (participant == null) return false;
                    participant.ApproachGenie = mode != WishMode.Lamp;
                    LinkedInteractionInstance = participant;
                    if (!Target.InteractionQueue.AddNext(participant)) return false;
                    if (!StartSync(true, false, null, 0f, false)) return false;
                    synced = true;
                    Actor.LoopIdle();
                    if (mode == WishMode.Lamp && !WishRendezvous.Approach(Actor, Target)) return false;
                    Actor.SynchronizationLevel = Sim.SyncLevel.Routed;
                    if (!Actor.WaitForSynchronizationLevelWithSim(Target, Sim.SyncLevel.Committed, 60f)) return false;
                    Actor.SynchronizationLevel = Sim.SyncLevel.Committed;
                }
                if (selection == null || !WishEffects.Eligible(genie, wisher, kind, mode, selection)) return false;
                StandardEntry(); entry = true;
                BeginCommodityUpdates(); updates = true;
                if (Actor != Target && !Actor.RouteTurnToFace(Target.Position)) return false;
                AnimateWish(mode, kind, genie, wisher);
                if (Actor.HasExitReason(ExitReason.Default) || wisher.HasExitReason(ExitReason.Default)) return false;
                return GenieWishes.Grant(Actor, Target, kind, mode, selection, lamp, delegate { committed = true; });
            }
            catch (ResetException) { throw; }
            catch (Exception error)
            {
                if (!WishRules.Concealed(kind)) JournalBootstrap.Report("Granting Genie wish", error);
                if (!committed) SpellKnowledge.Notify(Actor, "Arcana.Genie.Wishes.Unavailable");
                return committed;
            }
            finally
            {
                try
                {
                    if (participant != null)
                    {
                        if (synced)
                        {
                            FinishLinkedInteraction(true);
                            if (Simulator.CheckYieldingContext(false)) WaitForSyncComplete(10f);
                        }
                        else if (Target != null && Target.InteractionQueue != null)
                            Target.InteractionQueue.CancelInteraction(participant, false);
                    }
                }
                finally
                {
                    try
                    {
                        if (synced) Actor.ClearSynchronizationData();
                        if (updates) EndCommodityUpdates(committed);
                        if (entry) StandardExit();
                    }
                    finally
                    {
                        Sims3.Gameplay.Gameflow.Singleton.EnableSave(this);
                    }
                }
            }
        }

        private void AnimateWish(WishMode mode, WishKind kind, Sim genie, Sim wisher)
        {
            GenieWishTypes native;
            if (mode == WishMode.Lamp && GenieWishDialog.TryNativeAnimation(kind, wisher.HasTrait(TraitNames.Evil), out native))
            {
                EnterStateMachine("MakeWish", "Enter", "x", "y");
                SetParameter("WishType", native);
                AnimateSim("Exit");
                return;
            }
            genie.PlaySoloAnimation("a_genie_clap_x", true, ProductVersion.EP6);
            if (Actor.HasExitReason(ExitReason.Default)) return;
            VisualEffect effect = VisualEffect.Create("ep6GenieAppearSmoke_main");
            if (effect == null) return;
            effect.SetPosAndOrient(wisher.Position, Vector3.UnitX, Vector3.UnitZ);
            effect.SubmitOneShotEffect(VisualEffect.TransitionType.SoftTransition);
        }

        public override void Cleanup()
        {
            Sims3.Gameplay.Gameflow.Singleton.EnableSave(this);
            base.Cleanup();
        }

        [Persistable, DoesntRequireTuning]
        public sealed class Definition : InteractionDefinition<Sim, Sim, GrantWish>, Sims3.Gameplay.Interactions.IHasTraitIcon, Sims3.Gameplay.Interactions.IHasMenuPathIcon
        {
            public Sims3.SimIFace.ResourceKey GetTraitIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }
            public Sims3.SimIFace.ResourceKey GetPathIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }

            internal WishKind Kind = WishKind.Fortune;
            internal WishMode Mode;
            internal bool UsePicker;
            public Definition() { }
            internal Definition(WishMode mode) { Mode = mode; UsePicker = true; }

            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair)
            {
                if (Mode == WishMode.Lamp)
                {
                    GenieLamp lamp = WishLamp.Lamp(target);
                    return lamp == null ? JournalText.Get("Arcana.Genie.Wish.Dialog.MakeWish") : lamp.GetMakeWishInteractionName();
                }
                if (Mode == WishMode.Own) return JournalText.Get("Arcana.Genie.Wish.Menu.Own");
                return JournalText.Get("Arcana.Genie.Wish.Menu.Other");
            }

            public override string[] GetPath(bool female)
            {
                if (Mode == WishMode.Lamp) return new string[0];
                return new[] { GenieMenu.Root(female) };
            }

            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                if (autonomous || !UsePicker || !WishRules.IsMenuMode(Mode) || !GenieWishes.Allowed(actor, target, Mode, ref tooltip)) return false;
                Sim genie = Mode == WishMode.Lamp ? target : actor;
                Sim wisher = Mode == WishMode.Lamp ? actor : target;
                return GenieWishDialog.HasAvailable(genie, wisher, Mode);
            }
        }
    }

    internal static class GenieMenu
    {
        internal static readonly GreyedOutTooltipCallback SilentUnavailable = delegate { return string.Empty; };

        internal static string Root(bool female)
        {
            return SelectRoot(OccultGenie.CleanSim.Singleton.GetPath(female), JournalText.Get("Arcana.Genie.Menu"));
        }

        internal static string SelectRoot(string[] nativePath, string fallback)
        { return nativePath != null && nativePath.Length > 0 && !string.IsNullOrEmpty(nativePath[0]) ? nativePath[0] : fallback; }
    }

    internal sealed class GenieWishChoice : IGenieWish
    {
        internal readonly WishKind Kind;
        private readonly string name;
        private readonly string description;
        internal readonly string NativeIcon;
        private readonly bool disabled;

        internal GenieWishChoice(WishKind kind, string title, string details, string nativeIcon, bool disabled)
        { Kind = kind; name = title; description = details; NativeIcon = nativeIcon; this.disabled = disabled; }

        public string GetWishName() { return name; }
        public string GetWishDescription() { return description; }
        public bool IsDisabled() { return disabled; }
        public ResourceKey PrimaryIconKey
        {
            get
            {
                ResourceKey key = ResourceKey.CreatePNGKey(NativeIcon, ResourceUtils.ProductVersionToGroupId(ProductVersion.EP6));
                if (!World.ResourceExists(key)) key.GroupId = 0u;
                return key;
            }
        }
    }

    internal static class GenieWishDialog
    {
        internal static GenieWishChoice Show(Sim genie, Sim wisher, WishMode mode)
        {
            List<IGenieWish> choices = Build(genie, wisher, mode);
            return choices.Count == 0 ? null : GenieWishSelectionDialog.Show(choices) as GenieWishChoice;
        }

        internal static List<IGenieWish> Build(Sim genie, Sim wisher, WishMode mode)
        {
            List<IGenieWish> choices = new List<IGenieWish>();
            foreach (WishDefinition entry in WishCatalog.All)
            {
                if (!WishRules.CanOffer(entry, GameUtils.IsInstalled(entry.Product), mode == WishMode.Lamp)) continue;
                bool evil = wisher.HasTrait(TraitNames.Evil);
                bool disabled = !WishEffects.Eligible(genie, wisher, entry.Kind, mode, null);
                if (disabled && (mode != WishMode.Lamp || NativeName(entry.Kind, evil) == null)) continue;
                string name = DisplayName(entry, evil, wisher.IsFemale);
                string description = disabled ? JournalText.Get("Arcana.Genie.Wishes.Unavailable")
                    : Description(entry.Kind, evil, wisher.IsFemale);
                choices.Add(new GenieWishChoice(entry.Kind, name, description, Icon(entry.Kind, evil), disabled));
            }
            return choices;
        }

        internal static string DisplayName(WishDefinition entry, bool evil, bool female)
        {
            string nativeName = NativeName(entry.Kind, evil);
            if (nativeName != null)
                return Localization.LocalizeString(female, "Gameplay/ActorSystems/OccultGenie/MakeWish:" + nativeName);
            switch (entry.Kind)
            {
                case WishKind.CheatDeath: return JournalText.Get("Arcana.Genie.Wish.Dialog.CheatDeath");
                case WishKind.Youth: return JournalText.Get("Arcana.Genie.Wish.Dialog.Youth");
                case WishKind.Fame: return JournalText.Get("Arcana.Genie.Wish.Dialog.Fame");
                default: return JournalText.Get(entry.NameKey);
            }
        }

        internal static string NativeDescriptionName(WishKind kind, bool evil)
        {
            string name = NativeName(kind, evil);
            return name == null ? null : name.Substring(0, name.Length - 4) + "Description";
        }

        internal static string Description(WishKind kind, bool evil, bool female)
        {
            string name = NativeName(kind, evil);
            if (name != null)
                return new OccultGenie.GenieWishInstance(name, NativeDescriptionName(kind, evil), null, false, female).GetWishDescription();
            switch (kind)
            {
                case WishKind.CheatDeath: return JournalText.Get("Arcana.Genie.Wish.Dialog.Description.CheatDeath");
                case WishKind.Youth: return JournalText.Get("Arcana.Genie.Wish.Dialog.Description.Youth");
                case WishKind.Fame: return JournalText.Get("Arcana.Genie.Wish.Dialog.Description.Fame");
                default: return string.Empty;
            }
        }

        internal static bool HasAvailable(Sim genie, Sim wisher, WishMode mode)
        {
            foreach (WishDefinition entry in WishCatalog.All)
                if (WishEffects.Eligible(genie, wisher, entry.Kind, mode, null)) return true;
            return false;
        }

        internal static string NativeName(WishKind kind, bool evil)
        {
            switch (kind)
            {
                case WishKind.Fortune: return "FortuneName";
                case WishKind.WorldPeace: return evil ? "WorldMiseryName" : "WorldPeaceName";
                case WishKind.MoreWishes: return "MoreWishesName";
                case WishKind.Resurrect: return "RaiseDeadName";
                case WishKind.Love: return "MakeSimLoveMeName";
                case WishKind.LongLife: return "LongLifeName";
                case WishKind.LargeFamily: return "LargeFamilyName";
                case WishKind.Happiness: return "HappinessName";
                case WishKind.Beauty: return "BeautyName";
                case WishKind.FreeGenie: return "FreeGenieName";
                default: return null;
            }
        }

        internal static bool TryNativeAnimation(WishKind kind, bool evil, out GenieWishTypes animation)
        {
            switch (kind)
            {
                case WishKind.Fortune: animation = GenieWishTypes.Fortune; return true;
                case WishKind.Beauty: animation = GenieWishTypes.Beauty; return true;
                case WishKind.LongLife: animation = GenieWishTypes.LongLife; return true;
                case WishKind.Happiness: animation = GenieWishTypes.Happiness; return true;
                case WishKind.LargeFamily: animation = GenieWishTypes.LargeFamily; return true;
                case WishKind.Resurrect: animation = GenieWishTypes.Ressurect; return true;
                case WishKind.Love: animation = GenieWishTypes.Love; return true;
                case WishKind.WorldPeace: animation = evil ? GenieWishTypes.WorldMisery : GenieWishTypes.WorldPeace; return true;
                case WishKind.FreeGenie: animation = GenieWishTypes.FreeGenie; return true;
                case WishKind.MoreWishes: animation = GenieWishTypes.MoreWishes; return true;
                default:
                    animation = default(GenieWishTypes);
                    return false;
            }
        }

        internal static string Icon(WishKind kind, bool evil)
        {
            string nativeName = NativeName(kind, evil);
            if (nativeName == null)
                nativeName = kind == WishKind.CheatDeath ? "RaiseDeadName" : kind == WishKind.Youth ? "LongLifeName"
                    : kind == WishKind.Fame ? "BeautyName" : "HappinessName";
            return "w_genieWish_" + nativeName;
        }
    }

    internal enum WishKind
    {
        // Vitality, Heart and Success are reserved for old saves.
        Fortune = 0, Vitality = 1, Heart = 2, WorldPeace = 3, Resurrect = 4, MoreWishes = 5,
        Love = 6, LongLife = 7, LargeFamily = 8, Happiness = 9, Beauty = 10, FreeGenie = 11,
        CheatDeath = 12, Youth = 13, Success = 14, Fame = 15
    }

    internal enum WishMode
    {
        Other,
        Guaranteed,
        Own,
        Lamp
    }

    internal sealed class WishDefinition
    {
        internal readonly WishKind Kind;
        internal readonly string NameKey;
        internal readonly ProductVersion Product;
        internal readonly bool LampOnly;

        internal WishDefinition(WishKind kind, string name, ProductVersion product, bool lampOnly)
        {
            Kind = kind; NameKey = name; Product = product; LampOnly = lampOnly;
        }
    }

    internal static class WishCatalog
    {
        internal static readonly WishDefinition[] All =
        {
            new WishDefinition(WishKind.WorldPeace, "Arcana.Genie.Wishes.WorldPeace.Name", ProductVersion.EP6, false),
            new WishDefinition(WishKind.Resurrect, "Arcana.Genie.Wishes.Resurrect.Name", ProductVersion.EP6, false),
            new WishDefinition(WishKind.MoreWishes, "Arcana.Genie.Wishes.MoreWishes.Name", ProductVersion.EP6, true),
            new WishDefinition(WishKind.Love, "Arcana.Genie.Wishes.Love.Name", ProductVersion.EP6, false),
            new WishDefinition(WishKind.LongLife, "Arcana.Genie.Wishes.LongLife.Name", ProductVersion.EP6, false),
            new WishDefinition(WishKind.LargeFamily, "Arcana.Genie.Wishes.LargeFamily.Name", ProductVersion.EP6, false),
            new WishDefinition(WishKind.Happiness, "Arcana.Genie.Wishes.Happiness.Name", ProductVersion.EP6, false),
            new WishDefinition(WishKind.Fortune, "Arcana.Genie.Wishes.Fortune.Name", ProductVersion.EP6, false),
            new WishDefinition(WishKind.Beauty, "Arcana.Genie.Wishes.Beauty.Name", ProductVersion.EP6, false),
            new WishDefinition(WishKind.FreeGenie, "Arcana.Genie.Wishes.FreeGenie.Name", ProductVersion.EP6, true),
            new WishDefinition(WishKind.CheatDeath, "Arcana.Genie.Wishes.CheatDeath.Name", ProductVersion.EP6, false),
            new WishDefinition(WishKind.Youth, "Arcana.Genie.Wishes.Youth.Name", ProductVersion.EP4, false),
            new WishDefinition(WishKind.Fame, "Arcana.Genie.Wishes.Fame.Name", ProductVersion.EP3, false)
        };

        internal static WishDefinition Find(WishKind kind)
        {
            foreach (WishDefinition entry in All) if (entry.Kind == kind) return entry;
            return null;
        }
    }

    internal static class WishConsequences
    {
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly FieldInfo NativeLove = typeof(Relationship).GetField("mIsGenieWishRelationship", PrivateInstance);
        private static readonly FieldInfo Scandals = typeof(CelebrityManager).GetField("mDisgracefulActionQueue", PrivateInstance);

        internal static bool CanStartLove(Sim wisher, Sim other)
        {
            WishRecord own = WishState.Read(wisher.SimDescription, false);
            WishRecord theirs = WishState.Read(other.SimDescription, false);
            return (own == null || own.LoveRevealAt == 0) &&
                (theirs == null || theirs.TemporaryLoveTarget != wisher.SimDescription.SimDescriptionId);
        }

        internal static bool Love(Sim wisher, Sim other, bool succeeds, WishCommit commit)
        {
            Relationship relationship = Relationship.Get(wisher, other, false);
            if (relationship == null) return false;
            if (!succeeds)
            {
                WishRecord record = WishState.Read(wisher.SimDescription, true);
                if (record == null || NativeLove == null || !CanStartLove(wisher, other)) return false;
                record.TemporaryLoveHadNativeFlag = (bool)NativeLove.GetValue(relationship);
                relationship.GenieWishForLove();
                if (!relationship.AreRomantic()) return false;
                record.TemporaryLoveTarget = other.SimDescription.SimDescriptionId;
                record.ScheduleLoveReveal(WishState.After(24f));
            }
            else
                relationship.GenieWishForLove();
            commit.EffectApplied();
            GenieWishes.GiveMoodlet(wisher, BuffNames.WishForLove, 24f);
            GenieWishes.GiveMoodlet(other, BuffNames.WishForLove, 24f);
            EventTracker.SendEvent(EventTypeId.kWishForLove, wisher, other);
            return true;
        }

        internal static bool EndLove(Sim wisher, WishRecord state)
        {
            if (state.TemporaryLoveTarget == 0) return true;
            SimDescription other = SimDescription.Find(state.TemporaryLoveTarget);
            if (other == null) return false;
            Relationship relationship = Relationship.Get(wisher.SimDescription, other, false);
            if (relationship != null && !other.IsDead)
            {
                RemoveRomance(wisher.SimDescription, other, relationship, -100f);
                if (NativeLove != null) NativeLove.SetValue(relationship, state.TemporaryLoveHadNativeFlag);
            }
            state.TemporaryLoveTarget = 0;
            return true;
        }

        internal static void RemoveRomance(SimDescription left, SimDescription right, Relationship relationship, float liking)
        {
            if (relationship.AreRomantic() || left.Partner == right || right.Partner == left)
            {
                SocialCallback.BreakUpDescriptionsShared(left, right);
                relationship.ForceChangeState(liking < 0f ? LongTermRelationshipTypes.Enemy : LongTermRelationshipTypes.Acquaintance);
                if (NativeLove != null) NativeLove.SetValue(relationship, false);
            }
            relationship.LTR.SetLiking(liking);
        }

        internal static bool World(Sim sim, bool success, WishCommit commit)
        {
            WishRecord state = WishState.Read(sim.SimDescription, true);
            if (state == null || state.WorldEnds > 0) return false;
            bool misery = sim.HasTrait(TraitNames.Evil) == success;
            TraitNames trait = WorldTrait(misery);
            state.WorldOwnsTrait = !sim.HasTrait(trait);
            if (state.WorldOwnsTrait) sim.TraitManager.AddHiddenElement(trait);
            if (!sim.HasTrait(trait))
            {
                state.WorldOwnsTrait = false;
                return false;
            }
            state.WorldKind = (misery ? 2 : 1) + (success ? 0 : 2);
            state.WorldEnds = WishState.After(72f);
            commit.EffectApplied();
            UpdateWorld(sim, state, SimClock.CurrentTicks);
            if (success)
            {
                ActiveTopic.AddToSim(sim, "TalkAboutWorldPeaceMisery");
                EventTracker.SendEvent(misery ? EventTypeId.kWishForWorldMisery : EventTypeId.kWishForWorldPeace, sim);
            }
            return true;
        }

        private static TraitNames WorldTrait(bool misery)
        { return misery ? TraitNames.WishedWorldMisery : TraitNames.WishedWorldPeace; }

        internal static void UpdateWorld(Sim sim, WishRecord state, long now)
        {
            if (state.WorldEnds <= 0 || state.WorldKind < 1 || state.WorldKind > 4) return;
            bool misery = state.WorldKind % 2 == 0;
            bool success = state.WorldKind <= 2;
            BuffNames native = misery ? BuffNames.WishForWorldMisery : BuffNames.WishForWorldPeace;
            string privateName = misery ? "MiseryTurnedSour" : "PeaceTurnedSour";
            BuffNames display = success ? native : WishBuffs.Id(privateName);
            if (state.WorldEnds <= now)
            {
                if (state.WorldOwnsTrait) sim.TraitManager.RemoveElement(WorldTrait(misery));
                sim.BuffManager.RemoveElement(display);
                state.WorldEnds = 0;
                state.WorldKind = 0;
                state.WorldOwnsTrait = false;
                return;
            }
            if (!success && state.WorldOwnsTrait) sim.BuffManager.RemoveElement(native);
            float remaining = SimClock.ConvertFromTicks(state.WorldEnds - now, TimeUnit.Hours);
            if (!sim.BuffManager.HasElement(display))
            {
                if (success) GenieWishes.GiveMoodlet(sim, native, remaining);
                else GenieOutcomeBuffs.Give(sim, privateName, remaining);
            }
            BuffInstance active = sim.BuffManager.GetElement(display);
            if (active != null && active.TimeoutCount > remaining * 60f + 1f)
                active.TimeoutCount = remaining * 60f;
        }

        internal static bool Accuse(Sim sim)
        {
            if (Scandals == null) return false;
            DisgracefulActionEvent allegation = new DisgracefulActionEvent(EventTypeId.kSimCommittedDisgracefulAction, sim, DisgracefulActionType.FalselyAccused);
            EventTracker.SendEvent(allegation);
            IList queued = Scandals.GetValue(sim.CelebrityManager) as IList;
            return queued != null && queued.Contains(allegation);
        }
    }

    [Persistable]
    internal sealed class LampHandoff
    {
        internal GenieLamp Lamp;
        internal ulong PreviousHousehold;
        internal long ReturnQueuedAt;
        internal ulong ReceiverId;
    }

    internal static class WishLamp
    {
        [PersistableStatic] internal static List<LampHandoff> sHandoffs;
        private static readonly OpportunityNames[] FreedomSteps = {
            OpportunityNames.EP6_ReleaseGenie_FreezeLamp, OpportunityNames.EP6_ReleaseGenie_HeatLamp,
            OpportunityNames.EP6_ReleaseGenie_TakeUnderground, OpportunityNames.EP6_ReleaseGenie_SummonGenie };

        internal static GenieLamp Lamp(Sim genie)
        {
            OccultGenie occult = genie == null || genie.OccultManager == null ? null : genie.OccultManager.GetOccultType(OccultTypes.Genie) as OccultGenie;
            GenieLamp lamp = occult == null ? null : occult.LampOfGenie;
            return lamp == null || lamp.HasBeenDestroyed || lamp.mGenieDescription != genie.SimDescription ? null : lamp;
        }

        internal static bool Allowed(Sim genie, Sim wisher)
        {
            bool onCooldown;
            return Allowed(genie, wisher, out onCooldown);
        }

        internal static bool Allowed(Sim genie, Sim wisher, out bool onCooldown)
        {
            onCooldown = false;
            GenieLamp lamp = Lamp(genie);
            if (lamp == null || wisher == null || wisher == genie || wisher.SimDescription == null || !wisher.SimDescription.IsHuman || !WishEffects.CanReceive(wisher) ||
                genie.SimDescription.Household == Household.ActiveHousehold || genie.IsSelectable) return false;
            if (sHandoffs != null) foreach (LampHandoff handoff in sHandoffs) if (handoff.Lamp == lamp) return false;
            OccultGenie occult = genie.OccultManager.GetOccultType(OccultTypes.Genie) as OccultGenie;
            if (!occult.IsTiedToLamp || occult.Summoner != wisher || lamp.mRemainingWishes <= 0) return false;
            onCooldown = lamp.GenieCanMakeWishAlarm != AlarmHandle.kInvalidHandle;
            return !onCooldown;
        }

        internal static bool CanFree(Sim genie, Sim wisher)
        {
            if (!Allowed(genie, wisher) || !wisher.SimDescription.TeenOrAbove || wisher.OpportunityManager == null ||
                wisher.SimDescription.IsEP11Bot && !wisher.HasTrait(TraitNames.SentienceChip)) return false;
            foreach (OpportunityNames step in FreedomSteps) if (wisher.OpportunityManager.HasOpportunity(step)) return false;
            Relationship rel = Relationship.Get(wisher, genie, false);
            return rel != null && rel.CurrentLTR >= LongTermRelationshipTypes.GoodFriend;
        }

        internal static void Commit(GenieLamp lamp, Sim genie, Sim wisher, WishKind kind, bool success)
        {
            int delta = kind == WishKind.MoreWishes ? WishRules.MoreWishesDelta(success, success && RandomUtil.RandomChance(5f)) : -1;
            try
            {
                if (kind == WishKind.FreeGenie && !success)
                {
                    lamp.mRemainingWishes = Math.Max(0, lamp.mRemainingWishes + delta);
                }
                else
                    lamp.AdjustRemainingWishes(wisher, genie, delta);
            }
            finally
            {
                if (!lamp.HasBeenDestroyed && lamp.GenieCanMakeWishAlarm == AlarmHandle.kInvalidHandle)
                {
                    DaysOfTheWeek day = SimClock.DayAfter(SimClock.CurrentDayOfWeek);
                    long ticks = SimClock.GetTicksToNext(day) + SimClock.ConvertToTicks(7f, TimeUnit.Hours);
                    lamp.GenieCanMakeWishAlarm = lamp.AddAlarm(SimClock.ConvertFromTicks(ticks, TimeUnit.Minutes), TimeUnit.Minutes,
                        lamp.SetGenieCanWishAgain, "Genie Wait Day To Grant Next Wish", AlarmType.AlwaysPersisted);
                }
            }
        }

        internal static bool Escape(Sim genie, Sim previous, WishCommit commit)
        {
            GenieLamp lamp = Lamp(genie);
            if (lamp == null || genie.IsSelectable || genie.Household == Household.ActiveHousehold || previous.Household == null) return false;
            Sims3.Gameplay.Inventory original = lamp.InInventory && lamp.ItemComp != null ? lamp.ItemComp.InventoryParent : null;
            bool ownedFloor = original == null && lamp.InWorld && previous.LotHome != null && lamp.LotCurrent == previous.LotHome;
            if (!ownedFloor && (original == null || original.Owner != previous)) return false;
            Vector3 position = lamp.Position;
            LampHandoff handoff = new LampHandoff();
            handoff.Lamp = lamp; handoff.PreviousHousehold = previous.Household.HouseholdId; handoff.ReturnQueuedAt = SimClock.CurrentTicks;
            if (sHandoffs == null) sHandoffs = WorldStateOwnership.Own("lamp", new List<LampHandoff>());
            sHandoffs.Add(handoff);
            if (original != null && !original.TryToRemove(lamp)) { sHandoffs.Remove(handoff); return false; }
            bool queued = false;
            try
            {
                lamp.RemoveFromWorld();
                queued = lamp.PlayReturnToLamp();
            }
            finally
            {
                if (!queued)
                {
                    sHandoffs.Remove(handoff);
                    if (original != null) original.ForceAdd(lamp);
                    else if (ownedFloor)
                    {
                        lamp.SetPosition(position);
                        lamp.AddToWorld();
                    }
                }
            }
            if (!queued) return false;
            commit.EffectApplied();
            RemoveOldControl(genie);
            foreach (OpportunityNames step in FreedomSteps) previous.OpportunityManager.ClearOpportunity(OpportunityCategory.Special, step);
            return true;
        }

        internal static void Tick(Sim[] sims)
        {
            if (sHandoffs == null || sHandoffs.Count == 0) return;
            foreach (LampHandoff handoff in new List<LampHandoff>(sHandoffs))
            {
                GenieLamp lamp = handoff == null ? null : handoff.Lamp;
                if (lamp == null || lamp.HasBeenDestroyed) { sHandoffs.Remove(handoff); continue; }
                global::Sims3.Gameplay.Abstracts.GameObject registered = GlobalFunctions.ConvertGuidToObject<global::Sims3.Gameplay.Abstracts.GameObject>(lamp.ObjectId);
                if (registered == null) continue; // Not registered yet: retain the resumable handoff.
                if (!object.ReferenceEquals(registered, lamp)) { sHandoffs.Remove(handoff); continue; }
                if (lamp.mGenieDescription == null) continue;
                Sim summoned = lamp.mGenieDescription.CreatedSim;
                if (summoned != null)
                {
                    RemoveOldControl(summoned);
                    bool returning = summoned.CurrentInteraction is GenieLamp.ReturnToLamp ||
                        summoned.InteractionQueue != null && summoned.InteractionQueue.HasInteractionOfType(GenieLamp.ReturnToLamp.Singleton);
                    if (!returning && SimClock.CurrentTicks >= handoff.ReturnQueuedAt + SimClock.ConvertToTicks(5f, TimeUnit.Minutes))
                    {
                        handoff.ReturnQueuedAt = SimClock.CurrentTicks;
                        lamp.PlayReturnToLamp();
                    }
                    continue;
                }
                OccultGenie occult = lamp.mGenieDescription.OccultManager == null ? null :
                    lamp.mGenieDescription.OccultManager.GetOccultType(OccultTypes.Genie) as OccultGenie;
                if (occult == null) continue;
                Sim receiver = null;
                foreach (Sim next in sims)
                {
                    if (!CanReceiveLamp(next, handoff)) continue;
                    ulong id = next.SimDescription.SimDescriptionId;
                    if (id == handoff.ReceiverId) { receiver = next; break; }
                    if (receiver == null || id < receiver.SimDescription.SimDescriptionId) receiver = next;
                }
                if (receiver == null) continue;
                handoff.ReceiverId = receiver.SimDescription.SimDescriptionId;
                if (receiver.Inventory.TryToAdd(lamp))
                {
                    occult.Summoner = receiver;
                    sHandoffs.Remove(handoff);
                }
                else handoff.ReceiverId = 0;
            }
        }

        private static bool CanReceiveLamp(Sim next, LampHandoff handoff)
        {
            return next != null && !next.HasBeenDestroyed && next.SimDescription != null && next.SimDescription.IsHuman &&
                next.SimDescription.YoungAdultOrAbove && !next.SimDescription.IsDead && next.Household != null &&
                next.Household != Household.ActiveHousehold && next.Household.HouseholdId != handoff.PreviousHousehold &&
                next.LotHome != null && next.Inventory != null;
        }

        private static void RemoveOldControl(Sim genie)
        {
            genie.Interactions.RemoveAll(delegate(InteractionObjectPair pair) { return GenieWishMenu.IsLampWish(pair.InteractionDefinition); });
        }

        internal static void ResetSaved() { sHandoffs = null; }
    }

    internal sealed class WishSelection
    {
        internal Sim Lover;
        internal Urnstone Grave;
        internal SimDescription Dead;
    }

    internal static class WishEffects
    {
        internal static bool CanReceive(Sim target)
        {
            if (target == null || target.HasBeenDestroyed || target.SimDescription == null || !target.SimDescription.IsHuman ||
                target.InteractionQueue == null || target.BuffManager == null || target.TraitManager == null) return false;
            InteractionInstance current = target.CurrentInteraction;
            bool reaping = target.DeathReactionBroadcast != null || current is Urnstone.KillSim || current != null && current.InteractionDefinition is SocialInteractionB.DefinitionDeathInteraction;
            return WishRules.CanReceive(target.SimDescription.IsDead, (target.SimDescription.IsPlayableGhost || target.SimDescription.IsGhost && target.IsSelectable), reaping);
        }

        internal static bool Eligible(Sim genie, Sim target, WishKind kind, WishMode mode, WishSelection selection)
        {
            if (!CanReceive(target)) return false;
            WishDefinition definition = WishCatalog.Find(kind);
            if (definition == null || !WishRules.CanOffer(definition, GameUtils.IsInstalled(definition.Product), mode == WishMode.Lamp)) return false;
            SimDescription sim = target.SimDescription;
            switch (kind)
            {
                case WishKind.WorldPeace:
                    WishRecord world = WishState.Read(sim, false);
                    return (world == null || world.WorldEnds == 0) &&
                        !target.HasTrait(target.HasTrait(TraitNames.Evil) ? TraitNames.WishedWorldMisery : TraitNames.WishedWorldPeace);
                case WishKind.MoreWishes: return WishLamp.Lamp(genie) != null;
                case WishKind.Resurrect:
                    if (selection == null) return Graves(target).Count > 0;
                    return selection.Grave != null && !selection.Grave.HasBeenDestroyed && selection.Dead != genie.SimDescription &&
                        selection.Grave.DeadSimsDescription == selection.Dead && Graves(target).Contains(selection.Grave);
                case WishKind.Love:
                    if (sim.IsEP11Bot && !target.HasTrait(TraitNames.CapacityToLoveChip)) return false;
                    List<Sim> lovers = Lovers(target);
                    return selection == null ? lovers.Count > 0 : lovers.Contains(selection.Lover);
                case WishKind.LongLife: return !sim.IsEP11Bot && !sim.IsFrankenstein && !target.HasTrait(TraitNames.WishedForLongLife) && sim.AgingState != null;
                case WishKind.LargeFamily: return !sim.IsMummy && !target.IsSimBot && !sim.IsEP11Bot &&
                    !target.HasTrait(TraitNames.WishedForLargeFamily);
                case WishKind.Happiness:
                    WishRecord joy = WishState.Read(sim, false);
                    return (joy == null || joy.JoyEnds == 0) && !target.BuffManager.HasElement(WishBuffs.ConcealedHappiness) &&
                        !target.HasTrait(TraitNames.WishedForHappiness) && !target.BuffManager.HasElement(WishBuffs.BorrowedJoy) && (!sim.IsEP11Bot || target.HasTrait(TraitNames.HumanEmotionChip));
                case WishKind.Fortune: return sim.Household != null;
                case WishKind.Beauty: return sim.TeenOrAbove && !target.HasTrait(TraitNames.WishedForBeauty) && !WishBuffs.HasBeautyPenalty(target);
                case WishKind.FreeGenie: return WishLamp.CanFree(genie, target);
                case WishKind.CheatDeath:
                    WishRecord protection = WishState.Read(sim, false);
                    return DeathManagement.ProtectionAvailable && !sim.IsDead && sim.TeenOrAbove && !sim.IsEP11Bot
                        && (protection == null || !protection.DeathProtection && !protection.DeathProtectionAttempted);
                case WishKind.Youth: return CanUseYouth(target);
                case WishKind.Fame: return sim.TeenOrAbove && target.CelebrityManager != null && WishRules.CanGainFame(target.CelebrityManager.Level,
                    GameUtils.IsInstalled(ProductVersion.EP3), sim.CanBeCelebrity);
            }
            return false;
        }

        private static bool CanUseYouth(Sim target)
        {
            if (!WishAgeDown.CanRun || !GameUtils.IsInstalled(ProductVersion.EP4) || !target.SimDescription.Adult && !target.SimDescription.Elder) return false;
            GreyedOutTooltipCallback tooltip = null;
            return target.SimDescription.AgingState != null && new YoungAgainPotion { IsMixedDrink = true }.UsePotionTest(target, ref tooltip);
        }

        private static bool Romantic(Sim wisher, Sim other)
        {
            if (other == null || other == wisher || other.HasBeenDestroyed || other.SimDescription == null || !CanReceive(other) ||
                !wisher.SimDescription.TeenOrAbove || !other.SimDescription.TeenOrAbove || wisher.SimDescription.Teen != other.SimDescription.Teen ||
                GenieAbilities.IsGenie(other) || (other.OccultManager != null && other.OccultManager.HasOccultType(OccultTypes.TimeTraveler)) ||
                other.SimDescription.IsEP11Bot != wisher.SimDescription.IsEP11Bot) return false;
            if (wisher.Genealogy == null || other.Genealogy == null || wisher.Genealogy.IsSufficientlyRelatedToRuleOutRomance(other.Genealogy)) return false;
            return OccultImaginaryFriend.CanSimGetRomanticWithSim(wisher, other) && wisher.CanGetRomantic(other, false) &&
                WishConsequences.CanStartLove(wisher, other);
        }

        internal static List<Sim> Lovers(Sim target)
        {
            List<Sim> result = new List<Sim>();
            if (target.SocialComponent != null)
                foreach (Sim other in target.SocialComponent.GetRelationshipsWithLikingAbove(WishRules.RomanceMinLiking)) if (Romantic(target, other)) result.Add(other);
            return result;
        }

        private static List<Urnstone> Graves(Sim wisher)
        {
            List<Urnstone> result = new List<Urnstone>();
            List<Sim> known = new List<Sim>();
            if (wisher.SocialComponent != null)
                foreach (Sim other in wisher.SocialComponent.GetRelationshipsWithLikingAbove(WishRules.RomanceMinLiking))
                    if (other != null && other.SimDescription != null && other.SimDescription.IsPlayableGhost) known.Add(other);
            foreach (Urnstone grave in GhostGraves.Available())
            {
                if (grave.MyGhost == wisher) continue;
                if (grave.InInventory ? wisher.Inventory != null && wisher.Inventory.Contains(grave) :
                    grave.LotCurrent == LotManager.ActiveLot || grave.LotCurrent == wisher.LotCurrent ||
                    grave.LotCurrent == wisher.LotHome || known.Contains(grave.MyGhost)) result.Add(grave);
            }
            return result;
        }

        private static bool ResolveGhost(Sim wisher, WishSelection selected, bool resurrect, WishCommit commit)
        {
            Urnstone grave = selected.Grave;
            SimDescription dead = selected.Dead;
            if (!GhostGraves.Ready(grave) || grave.DeadSimsDescription != dead || wisher.LotCurrent == null) return false;
            Sim original = dead.CreatedSim;
            bool playable = dead.IsPlayableGhost;
            try
            {
                if (original == null && !grave.GhostSpawn(false, wisher.Position, wisher.LotCurrent, false, 5f)) return false;
                Sim ghost = dead.CreatedSim;
                if (ghost == null || ghost == wisher || ghost.SimDescription != dead || grave.MyGhost != ghost ||
                    !GhostGraves.Ready(grave) || ghost.Autonomy == null || ghost.Motives == null) return false;
                if (!resurrect)
                {
                    commit.EffectApplied();
                    return true;
                }
                ghost.InteractionQueue.CancelAllInteractions();
                if (!GhostGraves.Ready(grave) || grave.MyGhost != ghost || dead.IsPlayableGhost != playable) return false;
                grave.GhostToSim(ghost, true, !playable);
                if (dead.IsDead || dead.IsGhost) return false;
                commit.EffectApplied();
                ghost.UpdateWalkStyle();
                EventTracker.SendEvent(EventTypeId.kResurrectedSim, wisher, ghost);
                return true;
            }
            finally
            {
                if (resurrect ? !dead.IsDead && !dead.IsGhost :
                    original == null && dead.CreatedSim != null && !dead.CreatedSim.HasBeenDestroyed)
                    commit.EffectApplied();
            }
        }

        internal static WishSelection Select(Sim wisher, WishKind kind)
        {
            WishSelection result = new WishSelection();
            if (kind == WishKind.Love) result.Lover = Pick(Lovers(wisher), kind) as Sim;
            if (kind == WishKind.Resurrect) result.Grave = Pick(Graves(wisher), kind) as Urnstone;
            if (result.Grave != null) result.Dead = result.Grave.DeadSimsDescription;
            return kind == WishKind.Love && result.Lover == null || kind == WishKind.Resurrect && result.Grave == null ? null : result;
        }

        private static object Pick<T>(List<T> choices, WishKind kind) where T : class
        {
            List<ObjectPicker.RowInfo> rows = new List<ObjectPicker.RowInfo>();
            foreach (T choice in choices)
            {
                Sim sim = choice as Sim;
                Urnstone grave = choice as Urnstone;
                SimDescription desc = sim != null ? sim.SimDescription : grave.DeadSimsDescription;
                rows.Add(new ObjectPicker.RowInfo(choice, new List<ObjectPicker.ColumnInfo> {
                    new ObjectPicker.ThumbAndTextColumn(desc.GetThumbnailKey(ThumbnailSize.Large, 0), desc.FullName) }));
            }
            string tabIcon = kind == WishKind.Resurrect ? "DeadSimImage" : "RelationshipSimImage";
            List<ObjectPicker.RowInfo> selected = ObjectPickerDialog.Show(true, ModalDialog.PauseMode.PauseSimulator,
                GenieWishDialog.DisplayName(WishCatalog.Find(kind), false, false), Localization.LocalizeString("Ui/Caption/ObjectPicker:OK"),
                Localization.LocalizeString("Ui/Caption/ObjectPicker:Cancel"),
                new List<ObjectPicker.TabInfo> { new ObjectPicker.TabInfo(tabIcon, Localization.LocalizeString("Ui/Tooltip/CAS/LoadSim:Header"), rows) },
                new List<ObjectPicker.HeaderInfo> { new ObjectPicker.HeaderInfo("Ui/Caption/ObjectPicker:Name", "Ui/Tooltip/ObjectPicker:Name", 500) }, 1);
            return selected == null || selected.Count == 0 ? null : selected[0].Item;
        }

        internal static bool Apply(Sim genie, Sim wisher, WishKind kind, bool success, WishSelection selected, WishCommit commit)
        {
            if (!success) return Fail(genie, wisher, kind, selected, commit);
            SimDescription sim = wisher.SimDescription;
            switch (kind)
            {
                case WishKind.WorldPeace:
                    return WishConsequences.World(wisher, true, commit);
                case WishKind.Resurrect: return ResolveGhost(wisher, selected, true, commit);
                case WishKind.MoreWishes:
                    commit.EffectApplied();
                    EventTracker.SendEvent(EventTypeId.kWishForMoreWishes, wisher);
                    return true;
                case WishKind.Love:
                    return Romantic(wisher, selected.Lover) && WishConsequences.Love(wisher, selected.Lover, true, commit);
                case WishKind.LongLife:
                    if (!GrantTrait(wisher, TraitNames.WishedForLongLife, commit)) return false;
                    EventTracker.SendEvent(EventTypeId.kWishForLongLife, wisher);
                    return true;
                case WishKind.LargeFamily:
                    if (!GrantTrait(wisher, TraitNames.WishedForLargeFamily, commit)) return false;
                    wisher.BuffManager.AddElement(BuffNames.WishForLargeFamily, Origin.FromGenie);
                    EventTracker.SendEvent(EventTypeId.kWishForLargeFamily, wisher);
                    return true;
                case WishKind.Happiness:
                    if (!GrantTrait(wisher, TraitNames.WishedForHappiness, commit)) return false;
                    wisher.BuffManager.AddElement(BuffNames.WishHappiness, Origin.FromGenie);
                    EventTracker.SendEvent(EventTypeId.kWishForHappiness, wisher);
                    return true;
                case WishKind.Fortune:
                    Household household = wisher.Household;
                    if (household == null) return false;
                    int oldFunds = household.FamilyFunds;
                    try { household.ModifyFamilyFunds(WishRules.Fortune); }
                    finally { if (household.FamilyFunds != oldFunds) commit.EffectApplied(); }
                    if (!commit.Applied) return false;
                    EventTracker.SendEvent(EventTypeId.kWishForFortune, wisher);
                    return true;
                case WishKind.Beauty:
                    if (!GrantTrait(wisher, TraitNames.WishedForBeauty, commit)) return false;
                    EventTracker.SendEvent(EventTypeId.kWishForBeauty, wisher);
                    return true;
                case WishKind.FreeGenie:
                    if (!wisher.OpportunityManager.AddOpportunityNow(OpportunityNames.EP6_ReleaseGenie_FreezeLamp, true, false)) return false;
                    commit.EffectApplied();
                    return true;
                case WishKind.CheatDeath:
                    WishRecord protection = WishState.Read(sim, true);
                    if (protection == null) return false;
                    protection.DeathProtection = true;
                    protection.DeathProtectionAttempted = true;
                    commit.EffectApplied();
                    return true;
                case WishKind.Youth:
                    return false;
                case WishKind.Fame:
                    uint level = wisher.CelebrityManager.Level;
                    try { wisher.CelebrityManager.ForceSetLevel(level + 1); }
                    finally { if (wisher.CelebrityManager.Level != level) commit.EffectApplied(); }
                    return commit.Applied;
                default:
                    return false;
            }
        }

        private static bool GrantTrait(Sim wisher, TraitNames trait, WishCommit commit)
        {
            try { wisher.TraitManager.AddHiddenElement(trait); }
            finally { if (wisher.HasTrait(trait)) commit.EffectApplied(); }
            return commit.Applied;
        }

        private static bool Fail(Sim genie, Sim wisher, WishKind kind, WishSelection selected, WishCommit commit)
        {
            SimDescription sim = wisher.SimDescription;
            float hours = 24f;
            string moodlet;
            switch (kind)
            {
                case WishKind.WorldPeace:
                    return WishConsequences.World(wisher, false, commit);
                case WishKind.Resurrect:
                    if (!ResolveGhost(wisher, selected, false, commit)) return false;
                    moodlet = "UnfinishedBusiness";
                    break;
                case WishKind.MoreWishes:
                    commit.EffectApplied();
                    moodlet = "EmptyLamp";
                    break;
                case WishKind.Love:
                    return Romantic(wisher, selected.Lover) && WishConsequences.Love(wisher, selected.Lover, false, commit);
                case WishKind.LongLife:
                    if (!WishAging.LoseDays(wisher, 2f, false)) return false;
                    commit.EffectApplied();
                    moodlet = "BorrowedTime";
                    break;
                case WishKind.LargeFamily:
                    if (!GenieOutcomeBuffs.TryGive(wisher, "EmptyNest", 48f)) return false;
                    commit.EffectApplied();
                    return true;
                case WishKind.Happiness:
                    WishRecord joy = WishState.Read(sim, true);
                    if (joy == null) return false;
                    joy.JoyEnds = WishState.After(24f);
                    joy.SadEnds = WishState.After(48f);
                    joy.ConcealedJoy = true;
                    commit.EffectApplied();
                    WishBuffs.ShowConcealedJoy(wisher);
                    return true;
                case WishKind.Fortune:
                    if (!WishRepossession.Request(wisher)) return false;
                    commit.EffectApplied();
                    moodlet = "RepossessedWish";
                    break;
                case WishKind.Beauty:
                    GenieOutcomeBuffs.Give(wisher, "BeautyTurned", 48f);
                    commit.EffectApplied();
                    return true;
                case WishKind.FreeGenie:
                    if (!WishLamp.Escape(genie, wisher, commit)) return false;
                    moodlet = "GenieEscaped";
                    break;
                case WishKind.CheatDeath:
                    WishRecord protection = WishState.Read(sim, true);
                    if (protection == null) return false;
                    protection.DeathProtectionAttempted = true;
                    commit.EffectApplied();
                    return true;
                case WishKind.Youth:
                    if (!WishAging.LoseDays(wisher, 5f, true)) return false;
                    commit.EffectApplied();
                    moodlet = "FleetingYouth";
                    hours = 48f;
                    break;
                case WishKind.Fame:
                    if (wisher.CelebrityManager.Level > 0)
                    {
                        if (!WishConsequences.Accuse(wisher)) return false;
                        commit.EffectApplied();
                        return true;
                    }
                    moodlet = "BadName";
                    break;
                default:
                    return false;
            }
            GenieOutcomeBuffs.Give(wisher, moodlet, hours);
            commit.EffectApplied();
            return true;
        }
    }

    internal enum FateOutcome { DeathsDue = 0, ThingYouLoveMost = 1, ForgottenLove = 2, ChainsOfOld, FortunesDebt, Misfortune, SlapOnTheWrist }

    internal static class WishFate
    {
        internal static FateOutcome Select(float draw)
        {
            if (draw < 1f) return FateOutcome.DeathsDue;
            if (draw < 3f) return FateOutcome.ThingYouLoveMost;
            draw -= 3f;
            if (draw < 7f) return FateOutcome.ForgottenLove;
            if (draw < 22f) return FateOutcome.ChainsOfOld;
            if (draw < 42f) return FateOutcome.FortunesDebt;
            if (draw < 67f) return FateOutcome.Misfortune;
            return FateOutcome.SlapOnTheWrist;
        }

        internal static string Key(FateOutcome outcome)
        {
            switch (outcome)
            {
                case FateOutcome.DeathsDue: return "Arcana.Genie.Fate.DeathsDue";
                case FateOutcome.ThingYouLoveMost: return "Arcana.Genie.Fate.ThingYouLoveMost";
                case FateOutcome.ForgottenLove: return "Arcana.Genie.Fate.ForgottenLove";
                case FateOutcome.ChainsOfOld: return "Arcana.Genie.Fate.ChainsOfOld";
                case FateOutcome.FortunesDebt: return "Arcana.Genie.Fate.FortunesDebt";
                case FateOutcome.Misfortune: return "Arcana.Genie.Fate.FatesMisfortune";
                default: return "Arcana.Genie.Fate.SlapOnTheWrist";
            }
        }

        internal static bool Apply(Sim genie, FateOutcome outcome)
        {
            SimDescription desc = genie.SimDescription;
            SimDescription subject = desc;
            switch (outcome)
            {
                case FateOutcome.DeathsDue:
                    if (!DeathManagement.TryRequest(genie, SimDescription.DeathType.Electrocution))
                        outcome = FateOutcome.SlapOnTheWrist;
                    break;
                case FateOutcome.ThingYouLoveMost:
                    Relationship strongest = Strongest(desc);
                    SimDescription loved = strongest == null ? null : strongest.GetOtherSimDescription(desc);
                    if (loved == null || !DeathManagement.TryRequest(loved.CreatedSim, SimDescription.DeathType.Electrocution))
                        outcome = FateOutcome.SlapOnTheWrist;
                    else subject = loved;
                    break;
                case FateOutcome.ForgottenLove:
                    Relationship forgotten = Strongest(desc);
                    if (forgotten == null) return false;
                    subject = forgotten.GetOtherSimDescription(desc);
                    WishConsequences.RemoveRomance(desc, subject, forgotten, 0f);
                    break;
                case FateOutcome.ChainsOfOld:
                    WishRecord state = WishState.Read(desc, true);
                    if (state == null) return false;
                    state.FateSealEnds = WishState.After(CastingRules.ChainsHours);
                    GenieOutcomeBuffs.Give(genie, "Chains", CastingRules.ChainsHours);
                    break;
                case FateOutcome.FortunesDebt:
                    Household household = desc.Household;
                    if (household == null) return false;
                    household.ModifyFamilyFunds(-(int)(household.FamilyFunds * CastingRules.DebtShare));
                    break;
                case FateOutcome.Misfortune:
                    GenieWishes.GiveMoodlet(genie, BuffNames.FeelingUnlucky, CastingRules.MisfortuneHours);
                    break;
            }
            WishFeedback.Show(genie, subject.CreatedSim, Key(outcome), desc.FirstName, subject.FirstName);
            JournalBootstrap.RefreshMeter();
            return true;
        }

        private static Relationship Strongest(SimDescription genie)
        {
            IEnumerable<Relationship> relationships = Relationship.Get(genie);
            if (relationships == null) return null;
            Relationship strongest = null;
            ulong bestId = ulong.MaxValue;
            foreach (Relationship relationship in relationships)
            {
                SimDescription other = relationship.GetOtherSimDescription(genie);
                if (other == null || other == genie || !other.IsHuman || other.IsDead || !other.IsValidDescription) continue;
                bool partner = genie.Partner == other;
                bool bestPartner = strongest != null && genie.Partner == strongest.GetOtherSimDescription(genie);
                if (strongest == null || partner && !bestPartner || partner == bestPartner &&
                    (relationship.LTR.Liking > strongest.LTR.Liking ||
                    relationship.LTR.Liking == strongest.LTR.Liking && other.SimDescriptionId < bestId))
                {
                    strongest = relationship;
                    bestId = other.SimDescriptionId;
                }
            }
            return strongest;
        }

        internal static void Update(Sim genie, WishRecord state)
        {
            long now = SimClock.CurrentTicks;
            if (state.FateSealEnds > now)
            {
                BuffNames chains = WishBuffs.Id("Chains");
                if (!genie.BuffManager.HasElement(chains))
                    GenieOutcomeBuffs.Give(genie, "Chains", SimClock.ConvertFromTicks(state.FateSealEnds - SimClock.CurrentTicks, TimeUnit.Hours));
            }
        }
    }

    internal sealed class WishReservation : IDisposable
    {
        [Persistable(false)] private static readonly Dictionary<ulong, bool> Participants = new Dictionary<ulong, bool>();
        private readonly ulong genie;
        private readonly ulong wisher;
        private bool released;

        private WishReservation(ulong genie, ulong wisher)
        {
            this.genie = genie;
            this.wisher = wisher;
        }

        internal static WishReservation TryAcquire(ulong genie, ulong wisher)
        {
            if (genie == 0 || wisher == 0 || Participants.ContainsKey(genie) || Participants.ContainsKey(wisher)) return null;
            Participants.Add(genie, true);
            if (wisher != genie) Participants.Add(wisher, true);
            return new WishReservation(genie, wisher);
        }

        public void Dispose()
        {
            if (released) return;
            released = true;
            Participants.Remove(genie);
            Participants.Remove(wisher);
        }
    }

    internal delegate void WishCommitSignal();

    internal sealed class WishCommit
    {
        private readonly WishCommitSignal pay;
        internal bool Applied { get; private set; }

        internal WishCommit(WishCommitSignal pay)
        { this.pay = pay; }

        internal void EffectApplied()
        {
            if (Applied) return;
            Applied = true;
            pay();
        }
    }

    internal static class WishRendezvous
    {
        internal static bool Approach(Sim wisher, Sim genie)
        {
            if (wisher == null || genie == null || wisher.HasBeenDestroyed || genie.HasBeenDestroyed) return false;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (wisher.HasExitReason(ExitReason.Default) || genie.HasBeenDestroyed || genie.LotCurrent == null) return false;
                Route route = wisher.CreateRoute();
                route.PlanToPointRadialRange(genie.Position, 1f, 3.5f, RouteDistancePreference.PreferNearestToRouteDestination,
                    RouteOrientationPreference.TowardsObject, genie.LotCurrent.LotId, new int[] { genie.RoomId });
                route.DoRouteFail = false;
                if (wisher.DoRoute(route)) return true;
                wisher.RemoveExitReason(ExitReason.RouteFailed);
            }
            return false;
        }
    }

    [Persistable]
    public sealed class WishParticipant : Interaction<Sim, Sim>
    {
        public static readonly InteractionDefinition Singleton = new Definition();
        internal bool ApproachGenie;
        protected override bool Run()
        {
            bool synced = false;
            try
            {
                if (!StartSync(false, false, null, 0f, false)) return false;
                synced = true;
                if (ApproachGenie && !WishRendezvous.Approach(Actor, Target)) return false;
                Actor.LoopIdle();
                Actor.SynchronizationLevel = Sim.SyncLevel.Committed;
                if (!Actor.WaitForSynchronizationLevelWithSim(Target, Sim.SyncLevel.Committed, 60f)) return false;
                FinishLinkedInteraction(false);
                WaitForSyncComplete(10f);
                return true;
            }
            finally
            {
                if (synced) Actor.ClearSynchronizationData();
            }
        }
        public override void Cleanup()
        {
            if (Actor != null && Actor.SynchronizationTarget == Target) Actor.ClearSynchronizationData();
            base.Cleanup();
        }
        [DoesntRequireTuning]
        private sealed class Definition : InteractionDefinition<Sim, Sim, WishParticipant>
        {
            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip) { return true; }
            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair)
            { return Localization.LocalizeString(actor.IsFemale, "Gameplay/Actors/Sim/GoMakeWish:InteractionName"); }
        }
    }

    internal static class WishFeedback
    {
        internal static string SuccessKey(WishKind kind, bool evil)
        {
            switch (kind)
            {
                case WishKind.WorldPeace: return evil ? "Arcana.Genie.Wish.Success.Misery" : "Arcana.Genie.Wish.Success.Peace";
                case WishKind.MoreWishes: return "Arcana.Genie.Wish.Success.More";
                case WishKind.Resurrect: return "Arcana.Genie.Wish.Success.Resurrect";
                case WishKind.Love: return "Arcana.Genie.Wish.Success.Love";
                case WishKind.LongLife: return "Arcana.Genie.Wish.Success.LongLife";
                case WishKind.LargeFamily: return "Arcana.Genie.Wish.Success.Family";
                case WishKind.Happiness: return "Arcana.Genie.Wish.Success.Happiness";
                case WishKind.Fortune: return "Arcana.Genie.Wish.Success.Fortune";
                case WishKind.Beauty: return "Arcana.Genie.Wish.Success.Beauty";
                case WishKind.FreeGenie: return "Arcana.Genie.Wish.Success.Freedom";
                case WishKind.CheatDeath: return "Arcana.Genie.Wish.Success.CheatDeath";
                case WishKind.Youth: return "Arcana.Genie.Wish.Success.Youth";
                case WishKind.Fame: return "Arcana.Genie.Wish.Success.Fame";
                default: return null;
            }
        }

        internal static void Show(Sim viewer, Sim subject, string key, params object[] args)
        {
            if (key == null || viewer == null || viewer.HasBeenDestroyed) return;
            ObjectGuid portrait = subject == null || subject.HasBeenDestroyed ? viewer.ObjectId : subject.ObjectId;
            viewer.ShowTNSIfSelectable(JournalText.Format(key, args), StyledNotification.NotificationStyle.kGameMessagePositive, portrait);
        }

        internal static void Result(Sim viewer, Sim wisher, WishKind kind, bool succeeded, bool scandal,
            string person, int amount)
        {
            if (succeeded && kind == WishKind.Youth) return;
            bool evil = wisher.HasTrait(Sims3.Gameplay.ActorSystems.TraitNames.Evil);
            string failure = succeeded ? null : kind == WishKind.WorldPeace && evil
                ? "Arcana.Genie.Wish.Failure.WorldMisery" : WishRules.FailureKey(kind, scandal);
            object detail = kind == WishKind.MoreWishes || kind == WishKind.Fortune ? (object)amount : person;
            Show(viewer, wisher, failure ?? SuccessKey(kind, evil), wisher.SimDescription.FirstName, detail);
        }
    }
}
