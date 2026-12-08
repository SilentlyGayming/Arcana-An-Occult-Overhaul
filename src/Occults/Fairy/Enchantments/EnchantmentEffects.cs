namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::Sims3.Gameplay;
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.Controllers;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.EventSystem;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Objects;
    using global::Sims3.Gameplay.Objects.FoodObjects;
    using global::Sims3.Gameplay.Objects.Gardening;
    using global::Sims3.Gameplay.Situations;
    using global::Sims3.Gameplay.Skills;
    using global::Sims3.Gameplay.Socializing;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;

    // What each enchantment does. Everything here reads the runtime's context maps, so a Sim or lot with no
    // enchantment costs a dictionary lookup and nothing is scanned.
    internal static class EnchantmentEffects
    {
        internal const float FocusAccuracy = 10f;
        internal const float BacklashShift = 0.25f;
        internal const float RegenerationBonus = 0.25f;
        internal const float SkillBonus = 0.25f;
        internal const float HydrationDecay = 0.75f;
        internal const float HexResistance = 75f;
        internal const float LuckChance = 25f;
        internal const float Radius = 10f;
        internal const float IndefiniteMinutes = OccultMoodlets.Indefinite * 60f;

        private const int Delight = 1, Gloom = 2, Luck = 4, Guest = 8, Temper = 16, Sunproof = 32;
        private static readonly string[] LeaseNames = { "EnchantedDelight", "EnchantedGloom", "EnchantedLuck", "EnchantedGuest", "EnchantedTemper", "EnchantedDaywalker" };

        private static readonly Dictionary<ulong, int> leases = new Dictionary<ulong, int>();
        private static readonly Dictionary<ulong, KeyValuePair<Motive, KeyValuePair<MotiveTuning, MotiveTuning>>> hydration
            = new Dictionary<ulong, KeyValuePair<Motive, KeyValuePair<MotiveTuning, MotiveTuning>>>();
        private static readonly Dictionary<ulong, VisitSituation> guests = new Dictionary<ulong, VisitSituation>();
        private static readonly Dictionary<ulong, long> pulses = new Dictionary<ulong, long>();

        // Skill gain modifiers and attraction scores are saved by the game, so what Arcana added must be saved too.
        [PersistableStatic] private static Dictionary<ulong, List<ulong>> sStudy = new Dictionary<ulong, List<ulong>>();
        [PersistableStatic] private static Dictionary<string, AttractionLease> sAttraction = new Dictionary<string, AttractionLease>();

        internal static CastingRules ModifyRules(Sim sim, CastingRules rules)
        {
            if (sim == null || sim.SimDescription == null || !EnchantmentRuntime.HasContext) return rules;
            if (EnchantmentRuntime.Carried(sim, "inventory_focus") != null) rules.EnchantAccuracy += FocusAccuracy;
            if (EnchantmentRuntime.Carried(sim, "inventory_misfortune") != null) rules.EnchantBacklash += BacklashShift;
            if (EnchantmentRuntime.Carried(sim, "inventory_steadiness") != null) rules.EnchantBacklash -= BacklashShift;
            if (EnchantmentRuntime.Carried(sim, "inventory_wellspring") != null) rules.EnchantRegeneration += RegenerationBonus;
            if (Near(sim, "household_bottomless_well")) rules.EnchantRegeneration += RegenerationBonus;
            return rules;
        }

        internal static bool Resists(Sim target)
        {
            return EnchantmentRuntime.Carried(target, "inventory_hex_proof") != null && RandomUtil.RandomChance(HexResistance);
        }

        // Second Chance is claimed when the Reaper arrives and spent only once the Sim has actually been spared.
        internal static EnchantmentRecord SecondChance(Sim target)
        {
            return EnchantmentRuntime.Carried(target, "inventory_second_chance");
        }

        internal static void SpendSecondChance(Sim target, EnchantmentRecord record)
        {
            if (record == null || !FairyEnchantments.Records.Contains(record)) return;
            EnchantmentRuntime.Consume(record);
            SpellKnowledge.Notify(target, "Arcana.Enchant.SecondChance");
        }

        private static bool Close(GameObject first, GameObject second)
        {
            return first.RoomId == second.RoomId && (first.Position - second.Position).LengthSqr() <= Radius * Radius;
        }

        private static bool Near(Sim sim, string recipe)
        {
            List<EnchantmentRecord> list = EnchantmentRuntime.PlacedOn(sim.LotCurrent);
            if (list == null || EnchantmentRuntime.BaneOn(sim.LotCurrent)) return false;
            foreach (EnchantmentRecord record in list)
            {
                if (record.Recipe != recipe || !EnchantmentRuntime.IsLive(record)) continue;
                GameObject obj = EnchantmentRuntime.Resolve(record);
                if (EnchantmentRuntime.IsPlaced(obj) && obj.LotCurrent == sim.LotCurrent && Close(obj, sim)) return true;
            }
            return false;
        }

        private static bool Due(ulong key, float hours)
        {
            long next;
            if (pulses.TryGetValue(key, out next) && next > SimClock.CurrentTicks) return false;
            pulses[key] = SimClock.CurrentTicks + SimClock.ConvertToTicks(hours, TimeUnit.Hours);
            return true;
        }

        internal static void Pulse(Sim[] sims)
        {
            Dictionary<ulong, int> wanted = new Dictionary<ulong, int>();
            Dictionary<ulong, Sim> seen = new Dictionary<ulong, Sim>();
            try
            {
                foreach (ulong id in new List<ulong>(EnchantmentRuntime.Carriers)) Carrier(id, wanted, seen);
                foreach (List<EnchantmentRecord> lot in new List<List<EnchantmentRecord>>(EnchantmentRuntime.Placed.Values)) Placed(lot, wanted, seen);
                // Never revoke indefinite leases from a partially collected source set after a failed pulse.
                Lease(wanted, seen);
                Restore(seen);
                RefreshAttraction(seen);
            }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Enchantment effects", error); }
            finally { EnchantedGhostPresentation.EndPulse(); }
        }

        private static Sim SimFor(ulong id)
        {
            SimDescription description = SimDescription.Find(id);
            Sim sim = description == null ? null : description.CreatedSim;
            return sim == null || sim.HasBeenDestroyed || !sim.InWorld ? null : sim;
        }

        private static void Want(Dictionary<ulong, int> wanted, Dictionary<ulong, Sim> seen, Sim sim, int flag)
        {
            ulong id = sim.SimDescription.SimDescriptionId;
            int current;
            wanted.TryGetValue(id, out current);
            wanted[id] = current | flag;
            seen[id] = sim;
        }

        private static void Carrier(ulong id, Dictionary<ulong, int> wanted, Dictionary<ulong, Sim> seen)
        {
            Sim sim = SimFor(id);
            if (sim == null || MagicSuppression.OnLot(sim.LotCurrent)) return;
            seen[id] = sim;
            EnchantmentRecord infusion = EnchantmentRuntime.Carried(sim, "inventory_infused_emotions");
            if (infusion != null && sim.SimDescription.IsHuman) Want(wanted, seen, sim, infusion.Emotion < 0 ? Gloom : Delight);
            if (EnchantmentRuntime.Carried(sim, "inventory_good_fortune") != null) Want(wanted, seen, sim, Luck);
            if (EnchantmentRuntime.Carried(sim, "inventory_daywalker") != null && sim.SimDescription.IsVampire && sim.BuffManager != null)
            {
                Want(wanted, seen, sim, Sunproof);
                // Heating Up owns both the smoke and the timeout into Too Much Sun.
                // Block new additions through the leased buff, and clear old/delayed stages.
                if (!sim.BuffManager.HasElement(FairyMoodlets.Id("EnchantedDaywalker")))
                    FairyMoodlets.Give(sim, FairyMoodlets.Id("EnchantedDaywalker"), IndefiniteMinutes);
                sim.BuffManager.RemoveElement(BuffNames.HeatingUp);
                sim.BuffManager.RemoveElement(BuffNames.TooMuchSun);
            }
            Study(sim, EnchantmentRuntime.Carried(sim, "inventory_quick_study") != null);
            Hydrate(sim, EnchantmentRuntime.Carried(sim, "inventory_tidebound") != null && sim.SimDescription.IsMermaid);
            Ghostly(sim, EnchantmentRuntime.Carried(sim, "inventory_looking_lively") != null && sim.SimDescription.IsGhost);
        }

        private static void Placed(List<EnchantmentRecord> records, Dictionary<ulong, int> wanted, Dictionary<ulong, Sim> seen)
        {
            foreach (EnchantmentRecord record in records)
            {
                if (!EnchantmentRuntime.IsLive(record)) continue;
                GameObject obj = EnchantmentRuntime.Resolve(record);
                if (!EnchantmentRuntime.IsPlaced(obj) || (record.Recipe != MagicSuppression.Bane && EnchantmentRuntime.BaneOn(obj.LotCurrent))) continue;
                switch (record.Recipe)
                {
                    case "household_infused_emotions":
                    case "household_bad_company":
                    case "household_be_our_guest":
                        foreach (Sim sim in obj.LotCurrent.GetSims())
                        {
                            if (sim == null || sim.SimDescription == null || !sim.SimDescription.IsHuman || sim.BuffManager == null || !Close(obj, sim)) continue;
                            if (record.Recipe == "household_infused_emotions") Want(wanted, seen, sim, record.Emotion < 0 ? Gloom : Delight);
                            else if (record.Recipe == "household_bad_company") { Want(wanted, seen, sim, Temper); Quarrel(sim, obj); }
                            else if (Welcome(sim)) Want(wanted, seen, sim, Guest);
                        }
                        break;
                    case "household_green_fingers":
                        foreach (Plant plant in obj.LotCurrent.GetObjects<Plant>())
                        {
                            if (plant == null || plant.HasBeenDestroyed || !plant.InWorld || !plant.Alive || !Close(obj, plant)) continue;
                            if (plant.WaterLevel < 75f) plant.WaterLevel = 100f;
                            if (plant.HasWeeds) plant.HasWeeds = false;
                        }
                        break;
                    case "household_good_as_new":
                        if (!obj.InUse && obj.IsRepairable && obj.Repairable != null && obj.Repairable.Broken)
                        {
                            SimDescription creator = SimDescription.Find(record.Creator);
                            obj.Repairable.ForceRepaired(creator == null ? null : creator.CreatedSim);
                        }
                        break;
                }
            }
        }

        // Guests near the enchanted object enjoy the visit and are invited to stay on; the invitation is withdrawn once they leave its reach.
        private static bool Welcome(Sim sim)
        {
            VisitSituation visit = VisitSituation.FindVisitSituationInvolvingGuest(sim);
            if (visit == null) return false;
            ulong id = sim.SimDescription.SimDescriptionId;
            if (!visit.AllowedToStayOver && !guests.ContainsKey(id))
            {
                visit.AllowedToStayOver = true;
                guests[id] = visit;
            }
            return true;
        }

        // Non-player Sims near Bad Company now and then start an argument through the game's own socials.
        private static void Quarrel(Sim sim, GameObject anchor)
        {
            if (sim.IsSelectable || sim.IsSleeping || sim.InteractionQueue == null || sim.InteractionQueue.Count > 1 || sim.LotCurrent == null
                || !Due(sim.SimDescription.SimDescriptionId ^ 0xBADC0A9A11UL, 2f) || !RandomUtil.RandomChance(15f)) return;
            foreach (Sim other in sim.LotCurrent.GetSims())
            {
                if (other == sim || other.SimDescription == null || !other.SimDescription.IsHuman || other.Interactions == null || !Close(anchor, other)) continue;
                foreach (InteractionObjectPair pair in other.Interactions)
                {
                    if (pair == null || pair.InteractionDefinition == null) continue;
                    string key = FairyMenu.ActionKey(pair.InteractionDefinition);
                    if (key != "Insult" && key != "Argue") continue;
                    InteractionInstanceParameters parameters = new InteractionInstanceParameters(pair, sim,
                        new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    GreyedOutTooltipCallback tooltip = null;
                    if (pair.InteractionDefinition.Test(ref parameters, ref tooltip) != InteractionTestResult.Pass) continue;
                    InteractionInstance argument = pair.InteractionDefinition.CreateInstanceFromParameters(ref parameters);
                    if (argument != null && sim.InteractionQueue.AddNextIfPossibleAfterCheckingForDuplicates(argument)) return;
                }
            }
        }

        // Moodlets have no native countdown; the combined set of active sources owns their lifetime.
        private static void Lease(Dictionary<ulong, int> wanted, Dictionary<ulong, Sim> seen)
        {
            foreach (ulong id in new List<ulong>(leases.Keys))
            {
                if (wanted.ContainsKey(id)) continue;
                SimDescription description = SimDescription.Find(id);
                Sim sim = description == null ? null : description.CreatedSim;
                if (sim != null) Apply(sim, leases[id], 0);
                leases.Remove(id);
            }
            foreach (KeyValuePair<ulong, int> entry in wanted)
            {
                Sim sim;
                if (!seen.TryGetValue(entry.Key, out sim)) continue;
                int previous;
                leases.TryGetValue(entry.Key, out previous);
                Apply(sim, previous, entry.Value);
                leases[entry.Key] = entry.Value;
            }
        }

        private static void Apply(Sim sim, int previous, int current)
        {
            if (sim.BuffManager == null) return;
            for (int i = 0; i < LeaseNames.Length; i++)
            {
                int flag = 1 << i;
                BuffNames buff = FairyMoodlets.Id(LeaseNames[i]);
                BuffInstance instance = sim.BuffManager.GetElement(buff);
                if ((current & flag) == 0)
                {
                    // Only our custom IDs with Arcana's source are leased by this system.
                    if (instance != null && instance.BuffOrigin == FairyMoodlets.Source(buff)) sim.BuffManager.RemoveElement(buff);
                    continue;
                }
                // Recreate old timed instances once when upgrading a save. Never
                // renew a persistent instance every pulse or display a countdown.
                if (instance == null || (instance.BuffOrigin == FairyMoodlets.Source(buff) && instance.TimeoutCount >= 0f))
                    FairyMoodlets.Give(sim, buff, IndefiniteMinutes);
            }
        }

        // Indefinite buffs can survive a save/travel even when their old source
        // cannot. Reconcile only our five custom IDs after the runtime is rebuilt.
        internal static void ReconcileSavedMoodlets(Sim sim)
        {
            if (sim == null || sim.HasBeenDestroyed || sim.SimDescription == null || sim.BuffManager == null) return;
            int wanted;
            leases.TryGetValue(sim.SimDescription.SimDescriptionId, out wanted);
            Apply(sim, 0, wanted);
        }

        private static void Study(Sim sim, bool active)
        {
            if (sim.SkillManager == null) return;
            if (sStudy == null) sStudy = new Dictionary<ulong, List<ulong>>();
            ulong id = sim.SimDescription.SimDescriptionId;
            List<ulong> applied;
            sStudy.TryGetValue(id, out applied);
            if (!active)
            {
                if (applied == null) return;
                foreach (ulong skill in applied) sim.SkillManager.SubtractFromSkillGainModifier((SkillNames)skill, SkillBonus);
                sStudy.Remove(id);
                return;
            }
            if (applied == null) sStudy[id] = applied = new List<ulong>();
            foreach (Skill skill in SkillManager.SkillDictionary)
            {
                ulong guid = (ulong)skill.Guid;
                if (applied.Contains(guid)) continue;
                sim.SkillManager.AddToSkillGainModifier(skill.Guid, SkillBonus);
                applied.Add(guid);
            }
        }

        private static void Hydrate(Sim sim, bool active)
        {
            ulong id = sim.SimDescription.SimDescriptionId;
            KeyValuePair<Motive, KeyValuePair<MotiveTuning, MotiveTuning>> old;
            bool had = hydration.TryGetValue(id, out old);
            Motive motive = sim.Motives == null ? null : sim.Motives.GetMotive(CommodityKind.MermaidDermalHydration);
            if (had && (!active || old.Key != motive || motive.Tuning != old.Value.Value))
            {
                if (old.Key != null && old.Key.Tuning == old.Value.Value) old.Key.Tuning = old.Value.Key;
                hydration.Remove(id);
                had = false;
            }
            if (!active || had || motive == null || motive.Tuning == null) return;
            MotiveTuning original = motive.Tuning;
            MotiveTuning slower = MotiveDecay.Scaled(original, HydrationDecay);
            if (slower == null) return;
            motive.Tuning = slower;
            hydration[id] = new KeyValuePair<Motive, KeyValuePair<MotiveTuning, MotiveTuning>>(motive, new KeyValuePair<MotiveTuning, MotiveTuning>(original, slower));
        }

        // Presentation only: keep the Sim's ghost identity, death data and aging intact.
        private static void Ghostly(Sim sim, bool active)
        {
            if (active) EnchantedGhostPresentation.Apply(sim);
            else EnchantedGhostPresentation.Restore(sim);
        }

        // Sims who carried an effect last pulse but no longer qualify get their native state back.
        private static void Restore(Dictionary<ulong, Sim> seen)
        {
            if (sStudy != null)
                foreach (ulong id in new List<ulong>(sStudy.Keys))
                {
                    if (seen.ContainsKey(id) && EnchantmentRuntime.Carried(seen[id], "inventory_quick_study") != null) continue;
                    Sim sim = SimFor(id);
                    if (sim != null) Study(sim, false);
                }
            foreach (ulong id in new List<ulong>(hydration.Keys))
            {
                if (seen.ContainsKey(id) && EnchantmentRuntime.Carried(seen[id], "inventory_tidebound") != null) continue;
                Sim sim = SimFor(id);
                if (sim != null) Hydrate(sim, false);
                else hydration.Remove(id);
            }
            foreach (ulong id in EnchantedGhostPresentation.ActiveIds)
            {
                if (seen.ContainsKey(id) && EnchantmentRuntime.Carried(seen[id], "inventory_looking_lively") != null) continue;
                Sim sim = SimFor(id);
                if (sim != null) Ghostly(sim, false);
                else EnchantedGhostPresentation.Forget(id);
            }
            foreach (ulong id in new List<ulong>(guests.Keys))
            {
                int flags;
                if (leases.TryGetValue(id, out flags) && (flags & Guest) != 0) continue;
                VisitSituation visit = guests[id];
                Sim sim = SimFor(id);
                if (sim != null && visit != null && VisitSituation.FindVisitSituationInvolvingGuest(sim) == visit) visit.AllowedToStayOver = false;
                guests.Remove(id);
            }
        }

        // Head Turner adds to the native attraction score of valid pairs on the carrier's lot and takes it back afterwards.
        private static void RefreshAttraction(Dictionary<ulong, Sim> seen)
        {
            if (sAttraction == null) sAttraction = new Dictionary<string, AttractionLease>();
            Dictionary<string, bool> keep = new Dictionary<string, bool>();
            foreach (Sim carrier in seen.Values)
            {
                if (EnchantmentRuntime.Carried(carrier, "inventory_head_turner") == null || !carrier.SimDescription.TeenOrAbove || carrier.LotCurrent == null) continue;
                foreach (Sim other in carrier.LotCurrent.GetSims())
                {
                    if (other == carrier || other.SimDescription == null || !carrier.SimDescription.CanHaveRomanceWith(other.SimDescription)
                        || !other.SimDescription.CanHaveRomanceWith(carrier.SimDescription)
                        || !other.SimDescription.CheckAutonomousGenderPreference(carrier.SimDescription)) continue;
                    Relationship relationship = Relationship.Get(carrier, other, false);
                    if (relationship == null) continue;
                    string key = AttractionLease.Key(carrier.SimDescription.SimDescriptionId, other.SimDescription.SimDescriptionId);
                    keep[key] = true;
                    AttractionLease lease;
                    if (sAttraction.TryGetValue(key, out lease) && relationship.AttractionScore == lease.Applied) continue;
                    relationship.CalculateAttractionScore();
                    float score = relationship.AttractionScore;
                    if (float.IsNaN(score) || float.IsInfinity(score)) continue;
                    lease = new AttractionLease();
                    lease.A = carrier.SimDescription.SimDescriptionId;
                    lease.B = other.SimDescription.SimDescriptionId;
                    lease.Original = score;
                    lease.Applied = score + Math.Max(5f, Relationship.kAttractionLifetimeRewardBonus);
                    relationship.AttractionScore = lease.Applied;
                    sAttraction[key] = lease;
                }
            }
            foreach (string key in new List<string>(sAttraction.Keys))
            {
                if (keep.ContainsKey(key)) continue;
                AttractionLease lease = sAttraction[key];
                SimDescription a = SimDescription.Find(lease.A), b = SimDescription.Find(lease.B);
                if (a == null || b == null) continue;
                Relationship relationship = Relationship.Get(a, b, false);
                if (relationship != null && relationship.AttractionScore == lease.Applied) relationship.AttractionScore = lease.Original;
                sAttraction.Remove(key);
            }
        }

        internal static void Released(EnchantmentRecord record)
        {
            EnchantmentText.Forget(record.Id);
        }

        internal static ListenerAction OnHarvest(Event e)
        {
            HarvestEvent harvest = e as HarvestEvent;
            GameObject plant = e.TargetObject as GameObject;
            if (harvest == null || plant == null || plant.LotCurrent == null || EnchantmentRuntime.BaneOn(plant.LotCurrent)) return ListenerAction.Keep;
            List<EnchantmentRecord> list = EnchantmentRuntime.PlacedOn(plant.LotCurrent);
            if (list == null) return ListenerAction.Keep;
            foreach (EnchantmentRecord record in list)
            {
                GameObject obj = record.Recipe == "household_green_fingers" ? EnchantmentRuntime.Resolve(record) : null;
                if (!EnchantmentRuntime.IsLive(record) || !EnchantmentRuntime.IsPlaced(obj) || obj.LotCurrent != plant.LotCurrent || !Close(obj, plant)) continue;
                Ingredient item = harvest.Harvestable as Ingredient;
                if (item != null && item.GetQuality() < Quality.Perfect) item.SetQuality(item.GetQuality() + 1);
                break;
            }
            return ListenerAction.Keep;
        }

        internal static ListenerAction OnDream(Event e)
        {
            DreamEvent dream = e as DreamEvent;
            Sim sim = e.Actor as Sim;
            if (dream != null && dream.IsFullfilled && dream.ActiveDreamNode != null && sim != null
                && EnchantmentRuntime.Carried(sim, "inventory_dream_big") != null)
                sim.SimDescription.IncrementLifetimeHappiness(dream.ActiveDreamNode.AchievementPoints * 0.25f);
            return ListenerAction.Keep;
        }

        // Buffs are not changed while the BuffManager is still raising its own event.
        internal static ListenerAction OnBuff(Event e)
        {
            Sim sim = e.Actor as Sim;
            if (sim == null || sim.SimDescription == null || sim.BuffManager == null || !EnchantmentRuntime.HasContext) return ListenerAction.Keep;
            if (sim.SimDescription.IsVampire && (sim.BuffManager.HasElement(BuffNames.HeatingUp) || sim.BuffManager.HasElement(BuffNames.TooMuchSun)) && EnchantmentRuntime.Carried(sim, "inventory_daywalker") != null)
                JournalBootstrap.RunLater(delegate
                {
                    if (sim.BuffManager != null && EnchantmentRuntime.Carried(sim, "inventory_daywalker") != null)
                    {
                        sim.BuffManager.RemoveElement(BuffNames.HeatingUp);
                        sim.BuffManager.RemoveElement(BuffNames.TooMuchSun);
                    }
                });
            if (EnchantmentRuntime.Carried(sim, "inventory_picture_of_health") == null) return ListenerAction.Keep;
            foreach (BuffNames condition in new BuffNames[] { BuffNames.Germy, BuffNames.AllergyHaze })
            {
                BuffInstance instance = sim.BuffManager.GetElement(condition);
                // One chance per illness episode; repeated buff events during the same day never stack into immunity.
                if (instance == null || !Due(sim.SimDescription.SimDescriptionId ^ (ulong)condition, 24f) || !RandomUtil.RandomChance(LuckChance)) continue;
                BuffNames remove = condition;
                JournalBootstrap.RunLater(delegate
                {
                    if (sim.BuffManager != null && EnchantmentRuntime.Carried(sim, "inventory_picture_of_health") != null && object.ReferenceEquals(sim.BuffManager.GetElement(remove), instance)) sim.BuffManager.RemoveElement(remove);
                });
            }
            return ListenerAction.Keep;
        }

        internal static ListenerAction OnDied(Event e)
        {
            SimDescriptionEvent death = e as SimDescriptionEvent;
            if (death != null && death.SimDescription != null)
            {
                EnchantmentRuntime.Bereave(death.SimDescription);
                EnchantmentRuntime.RefreshNow();
            }
            return ListenerAction.Keep;
        }

        internal static void Clear()
        {
            foreach (KeyValuePair<Motive, KeyValuePair<MotiveTuning, MotiveTuning>> item in hydration.Values)
                if (item.Key != null && item.Key.Tuning == item.Value.Value) item.Key.Tuning = item.Value.Key;
            hydration.Clear();
            EnchantedGhostPresentation.Clear();
            guests.Clear();
            leases.Clear();
            pulses.Clear();
            EnchantmentText.Clear();
        }

        internal static void ClearSaved()
        {
            sStudy = null;
            sAttraction = null;
        }
    }

    [Persistable]
    internal sealed class AttractionLease
    {
        internal ulong A, B;
        internal float Original, Applied;

        internal static string Key(ulong a, ulong b)
        {
            return Math.Min(a, b).ToString(System.Globalization.CultureInfo.InvariantCulture) + ":"
                + Math.Max(a, b).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    // A carried Homeward trinket offers one trip home a day from its carrier's own menu.
    public sealed class EnchantedHomeward : ImmediateInteraction<Sim, Sim>
    {
        public static readonly InteractionDefinition Singleton = new Definition();
        private const string Timer = "enchant.homeward";

        internal static void Install(Sim sim)
        {
            if (sim == null || sim.HasBeenDestroyed || sim.Interactions == null) return;
            foreach (InteractionObjectPair pair in sim.Interactions)
                if (pair != null && pair.InteractionDefinition == Singleton) return;
            sim.AddInteraction(Singleton, true);
        }

        private static string Blocked(Sim sim)
        {
            if (sim.LotHome == null || sim.LotCurrent == sim.LotHome || sim.InteractionQueue == null) return "";
            if (EnchantmentRuntime.Carried(sim, "inventory_homeward") == null) return "";
            if (MagicSuppression.OnLot(sim.LotHome)) return JournalText.Get("Arcana.Fairy.Cast.Suppressed");
            SpellKnowledgeSkill state = SpellKnowledge.Read(sim.SimDescription, false);
            long ready = state == null ? 0L : state.Timer(Timer);
            return ready > SimClock.CurrentTicks ? JournalText.Format("Arcana.Enchant.Homeward.Cooldown", FairyAbilityRules.TimeLeft(ready - SimClock.CurrentTicks)) : null;
        }

        protected override bool Run()
        {
            if (Actor != Target || Blocked(Actor) != null) return false;
            Lot home = Actor.LotHome;
            InteractionInstance teleport = Actor.CreateTeleportInstanceToPositionOnLot(home,
                delegate(Sim arrived, float progress)
                {
                    if (arrived == null || arrived.LotCurrent != home) return;
                    SpellKnowledgeSkill state = SpellKnowledge.Read(arrived.SimDescription, true);
                    if (state != null) state.SetTimer(Timer, SimClock.CurrentTicks + SimClock.ConvertToTicks(24f, TimeUnit.Hours));
                }, null);
            return teleport != null && Actor.InteractionQueue.AddNext(teleport);
        }

        public sealed class Definition : ImmediateInteractionDefinition<Sim, Sim, EnchantedHomeward>, IHasTraitIcon, IHasMenuPathIcon
        {
            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair)
            {
                return JournalText.Get("Arcana.Enchant.Homeward");
            }

            public ResourceKey GetTraitIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }
            public ResourceKey GetPathIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }

            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                if (autonomous || actor != target || actor == null) return false;
                string reason = Blocked(actor);
                if (reason == null) return true;
                if (reason.Length > 0) tooltip = InteractionInstance.CreateTooltipCallback(reason);
                return false;
            }
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::System.Reflection;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.Objects;
    using global::Sims3.Gameplay.UI;
    using global::Sims3.SimIFace;

    // A reversible disguise, never a resurrection or an edit to saved death data.
    internal static class EnchantedGhostPresentation
    {
        private sealed class Lease
        {
            internal Sim Sim;
            internal Urnstone Grave;
            internal ulong Template;
            internal bool RemovedWalk;
            internal bool Pending;
            internal bool Reversing;
            internal int Token;
        }
        private static readonly Dictionary<ulong, Lease> active = new Dictionary<ulong, Lease>();
        private static readonly Dictionary<ulong, Lease> templates = new Dictionary<ulong, Lease>();
        internal static IEnumerable<ulong> ActiveIds { get { return new List<ulong>(active.Keys); } }
        private static PrepareThumbnailObject nativePrepare;
        private static bool hooked;
        private static int nextToken;
        private static readonly Dictionary<ulong, bool> acquisitions = new Dictionary<ulong, bool>();

        internal static void MarkAcquired(Sim sim)
        {
            if (sim != null && sim.SimDescription != null && sim.SimDescription.IsGhost && !active.ContainsKey(sim.SimDescription.SimDescriptionId))
                acquisitions[sim.SimDescription.SimDescriptionId] = true;
        }

        internal static void EndPulse() { acquisitions.Clear(); }

        internal static bool Eligible(Sim sim)
        {
            return sim != null && !sim.HasBeenDestroyed && sim.InWorld && sim.SimDescription != null && sim.SimDescription.IsGhost &&
                EnchantmentRuntime.Carried(sim, "inventory_looking_lively") != null;
        }

        private static bool ValidGhost(Sim sim)
        {
            return sim != null && !sim.HasBeenDestroyed && sim.InWorld && sim.SimDescription != null && sim.SimDescription.IsGhost;
        }

        internal static bool Pending(Sim sim, int token)
        {
            Lease lease;
            return ValidGhost(sim) && active.TryGetValue(sim.SimDescription.SimDescriptionId, out lease) && lease.Sim == sim && lease.Pending && lease.Token == token && Eligible(sim) != lease.Reversing;
        }

        internal static bool Finish(Sim sim, int token)
        {
            if (!Pending(sim, token)) return false;
            Lease lease = active[sim.SimDescription.SimDescriptionId];
            lease.Pending = false;
            if (lease.Reversing) RestoreNative(sim, lease);
            else
            {
                Disguise(sim, lease);
                RefreshPortrait(sim);
            }
            return true;
        }

        private static void QueueReaction(Sim sim, Lease lease)
        {
            int token = lease.Token;
            JournalBootstrap.RunLater(delegate
            {
                if (!Pending(sim, token)) return;
                try
                {
                    if (sim.InteractionQueue == null || !sim.SimDescription.TeenOrAbove || sim.GetHiddenFlags() != HiddenFlags.Nothing)
                    { Finish(sim, token); return; }
                    InteractionInstance current = sim.CurrentInteraction;
                    LookingLivelyReaction reaction = LookingLivelyReaction.Singleton.CreateInstance(sim, sim,
                        new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as LookingLivelyReaction;
                    if (reaction == null) { Finish(sim, token); return; }
                    reaction.Token = token;
                    reaction.Reversing = lease.Reversing;
                    // Cancel the current action once, never clear unrelated queued interactions or force a protected interaction.
                    if (current != null && current.CancellableByPlayer) sim.InteractionQueue.CancelInteraction(current, false);
                    if (!sim.InteractionQueue.AddNext(reaction)) Finish(sim, token);
                }
                catch (ResetException) { throw; }
                catch (Exception error) { JournalBootstrap.ReportOnce("Queueing Looking Lively reaction", error); Finish(sim, token); }
            });
        }

        internal static void Apply(Sim sim)
        {
            ulong id = sim.SimDescription.SimDescriptionId;
            Lease lease;
            if (active.TryGetValue(id, out lease) && lease.Sim != sim) Forget(id);
            bool added = !active.TryGetValue(id, out lease);
            if (added)
            {
                lease = new Lease(); lease.Sim = sim; lease.Template = sim.ObjectId.Value; lease.Grave = Urnstone.FindGhostsGrave(sim);
                active[id] = lease; templates[sim.ObjectId.Value] = lease;
                HookThumbnails();
            }
            if (added && acquisitions.Remove(id))
            {
                lease.Pending = true;
                lease.Token = unchecked(++nextToken);
                QueueReaction(sim, lease);
                return;
            }
            // Reacquisition before a queued reversal commits: retain the existing disguise
            // and invalidate the old interaction without playing another transformation.
            if (lease.Pending && lease.Reversing)
            {
                lease.Pending = false;
                lease.Reversing = false;
                lease.Token = unchecked(++nextToken);
            }
            if (lease.Pending) return; // The interaction owns the first appearance swap.
            Disguise(sim, lease);
            if (added) RefreshPortrait(sim);
        }

        private static void Disguise(Sim sim, Lease lease)
        {
            if (lease.Grave != null && !lease.Grave.HasBeenDestroyed)
                lease.Grave.GhostTurnDeathEffectOff(VisualEffect.TransitionType.HardTransition);
            if (sim.SimRoutingComponent != null && sim.SimRoutingComponent.IsWalkStyleRequested(Sim.WalkStyle.GhostWalk))
            {
                sim.UnrequestWalkStyle(Sim.WalkStyle.GhostWalk);
                lease.RemovedWalk = true;
            }
            World.ObjectSetGhostState(sim.ObjectId, (uint)SimDescription.DeathType.None, (uint)sim.SimDescription.AgeGenderSpecies);
        }

        internal static void Restore(Sim sim)
        {
            if (sim == null || sim.SimDescription == null) return;
            ulong id = sim.SimDescription.SimDescriptionId;
            Lease lease;
            if (!active.TryGetValue(id, out lease)) return;
            if (!ValidGhost(sim) || lease.Sim != sim) { Forget(id); return; }
            if (Eligible(sim)) return; // Another live charm still protects this Sim.
            if (lease.Pending)
            {
                if (lease.Reversing) return; // Already queued; do not replay on upkeep.
                Forget(id); // Acquisition was cancelled before the body changed.
                return;
            }
            lease.Pending = true;
            lease.Reversing = true;
            lease.Token = unchecked(++nextToken);
            QueueReaction(sim, lease);
        }

        private static void RestoreNative(Sim sim, Lease lease)
        {
            Forget(sim.SimDescription.SimDescriptionId);
            if (sim.HasBeenDestroyed || !sim.SimDescription.IsGhost) return;
            // Native setup recreates the correct fire/electric/other death effects
            // for an existing ghost. Restore the shader/walk even if setup fails.
            try
            {
                World.ObjectSetGhostState(sim.ObjectId, (uint)sim.SimDescription.DeathStyle, (uint)sim.SimDescription.AgeGenderSpecies);
                if (lease.Grave != null && !lease.Grave.HasBeenDestroyed) lease.Grave.GhostSetup(sim, false, false);
            }
            finally
            {
                if (lease.RemovedWalk && sim.SimRoutingComponent != null && !sim.SimRoutingComponent.IsWalkStyleRequested(Sim.WalkStyle.GhostWalk))
                    sim.RequestWalkStyle(Sim.WalkStyle.GhostWalk);
                RefreshPortrait(sim);
            }
        }

        internal static void Forget(ulong id)
        {
            Lease lease;
            if (!active.TryGetValue(id, out lease)) return;
            active.Remove(id); templates.Remove(lease.Template);
            if (active.Count == 0) UnhookThumbnails();
        }

        private static void HookThumbnails()
        {
            if (hooked) return;
            try
            {
                // The public preparation event returns one bool for a multicast
                // delegate. A second observer would overwrite EA's success result.
                // Cache its verified private callback once and preserve its result
                // through a wrapper; reflection is never used in the render callback.
                if (nativePrepare == null)
                {
                    MethodInfo method = typeof(ThumbnailHelper).GetMethod("ThumbnailManager_OnPrepareObject", BindingFlags.NonPublic | BindingFlags.Static);
                    nativePrepare = (PrepareThumbnailObject)Delegate.CreateDelegate(typeof(PrepareThumbnailObject), method);
                }
                ThumbnailManager.OnPrepareObject -= nativePrepare;
                ThumbnailManager.OnPrepareObject += Prepare;
                hooked = true;
            }
            catch (Exception error) { JournalBootstrap.ReportOnce("Preparing Looking Lively portraits", error); }
        }

        private static void UnhookThumbnails()
        {
            if (!hooked) return;
            hooked = false;
            ThumbnailManager.OnPrepareObject -= Prepare;
            ThumbnailManager.OnPrepareObject += nativePrepare;
        }

        private static bool Prepare(ObjectGuid templateId, ObjectGuid targetId, int index, uint value1, uint value2,
            ThumbnailSize size, uint household, uint value3)
        {
            bool prepared = nativePrepare(templateId, targetId, index, value1, value2, size, household, value3);
            Lease lease;
            if (!prepared || templateId == targetId || !templates.TryGetValue(templateId.Value, out lease)) return prepared;
            if ((lease.Pending && !lease.Reversing) || lease.Sim == null || lease.Sim.HasBeenDestroyed || !lease.Sim.SimDescription.IsGhost) return prepared;
            // EA explicitly reapplies the death shader on its thumbnail clone.
            // Change that clone after EA has finished; the source Sim stays a ghost.
            World.ObjectSetGhostState(targetId, 0u, (uint)lease.Sim.SimDescription.AgeGenderSpecies);
            return prepared;
        }

        private static void RefreshPortrait(Sim sim)
        {
            ThumbnailKey key = sim.GetThumbnailKey();
            foreach (ThumbnailSize size in new ThumbnailSize[] { ThumbnailSize.Small, ThumbnailSize.Medium, ThumbnailSize.Large, ThumbnailSize.ExtraLarge })
            {
                key.mSize = size;
                ThumbnailManager.InvalidateThumbnail(key);
            }
            if (Responder.Instance != null)
            {
                HudModel hud = Responder.Instance.HudModel as HudModel;
                if (hud != null) hud.NotifySimChanged(sim.ObjectId);
            }
        }

        internal static void Clear()
        {
            try
            {
                foreach (Lease lease in new List<Lease>(active.Values))
                    if (lease.Sim != null && !lease.Sim.HasBeenDestroyed && lease.Sim.SimDescription != null && (!lease.Pending || lease.Reversing)) RestoreNative(lease.Sim, lease);
            }
            finally { acquisitions.Clear(); active.Clear(); templates.Clear(); UnhookThumbnails(); }
        }
    }
    public sealed class LookingLivelyReaction : Interaction<Sim, Sim>
    {
        public static readonly InteractionDefinition Singleton = new Definition();
        [Persistable(false)] internal int Token;
        [Persistable(false)] internal bool Reversing;
        internal const string Flash = "ep7TransformSimBack_main";
        internal const string FallbackFlash = "ep6GenieTargetSimDisappear_main";
        internal const string Animation = "a_arcana_lookingLively_x";

        protected override bool Run()
        {
            if (!EnchantedGhostPresentation.Pending(Actor, Token)) return false;
            if (Actor.Posture == null || !Actor.Posture.Satisfies(CommodityKind.Standing, null) ||
                Actor.GetHiddenFlags() != HiddenFlags.Nothing || Actor.GetObjectInRightHand() != null)
            {
                EnchantedGhostPresentation.Finish(Actor, Token);
                return false;
            }
            StandardEntry(false);
            try
            {
                if (!EnchantedGhostPresentation.Pending(Actor, Token)) return false;
                if (Reversing)
                {
                    // Keep the living body until the burst has begun. Yield only here,
                    // in Run, so reacquisition/cancellation can invalidate the token.
                    if (Actor.HasExitReason(ExitReason.Default)) return false;
                    bool started = PlayFlash(Flash, Sim.FXJoints.Pelvis);
                    if (!started) started = PlayFlash(FallbackFlash, Sim.FXJoints.Spine0);
                    if (started) Simulator.Sleep(6);
                    if (Actor.HasExitReason(ExitReason.Default) || !EnchantedGhostPresentation.Finish(Actor, Token)) return false;
                }
                else
                {
                    // Preserve the tested acquisition order and timing.
                    if (!EnchantedGhostPresentation.Finish(Actor, Token)) return false;
                    if (Actor.HasExitReason(ExitReason.Default)) return false;
                    if (!PlayFlash(Flash, Sim.FXJoints.Pelvis))
                        PlayFlash(FallbackFlash, Sim.FXJoints.Spine0);
                }
                Actor.PlaySoloAnimation(Animation, true, ProductVersion.BaseGame);
                return true;
            }
            finally { StandardExit(false, false); }
        }

        private bool PlayFlash(string name, Slot joint)
        {
            VisualEffect effect = null;
            bool created = false, attached = false, started = false, handedOff = false;
            try
            {
                effect = VisualEffect.Create(name);
                created = effect != null;
                if (!created) return false;
                attached = effect.ParentTo(Actor, joint);
                if (!attached) return false;
                // Native SubmitOneShotEffect uses Start(transition, false) followed
                // by SetAutoDestroy(true), but discards the Start return value.
                started = effect.Start(VisualEffect.TransitionType.SoftTransition, false);
                if (!started) return false;
                effect.SetAutoDestroy(true);
                handedOff = true;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception error)
            {
                JournalBootstrap.ReportOnce("Looking Lively effect " + name, error);
                return false;
            }
            finally
            {
                if (effect != null && !handedOff)
                {
                    try { effect.Dispose(); }
                    catch (Exception error) { JournalBootstrap.ReportOnce("Looking Lively effect cleanup", error); }
                }
                if (Cheats.sTestingCheatsEnabled)
                    JournalBootstrap.WriteLog("<LookingLivelyVFX><Effect>" + name + "</Effect><Created>" + created
                        + "</Created><Attached>" + attached + "</Attached><Started>" + started
                        + "</Started><AutoDestroy>" + handedOff + "</AutoDestroy><Reversing>" + Reversing + "</Reversing></LookingLivelyVFX>");
            }
        }

        public override void Cleanup()
        {
            // If the queued reaction was cancelled, reconcile the pending appearance in either direction.
            try { EnchantedGhostPresentation.Finish(Actor, Token); }
            finally { base.Cleanup(); }
        }

        public sealed class Definition : InteractionDefinition<Sim, Sim, LookingLivelyReaction>
        {
            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair)
            { return JournalText.Get("Arcana.Enchant.LookingLivelyReaction"); }
            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            { return actor == target && actor != null && actor.SimDescription != null && actor.SimDescription.IsGhost; }
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::Sims3.Gameplay.ActorSystems;

    // Native BuffManager.AddBuff asks each existing buff before applying a new
    // one. Prevent the sunlight stages before their VFX, alarms and motive drain
    // start; do not borrow SuperVampire or the Sparkly potion's other effects.
    public sealed class BuffEnchantedDaywalker : Buff
    {
        public BuffEnchantedDaywalker(BuffData data) : base(data) { }
        public override bool ShouldBlock(Buff incoming)
        {
            return incoming != null && (incoming.BuffGuid == BuffNames.HeatingUp || incoming.BuffGuid == BuffNames.TooMuchSun)
                || base.ShouldBlock(incoming);
        }
    }
}
