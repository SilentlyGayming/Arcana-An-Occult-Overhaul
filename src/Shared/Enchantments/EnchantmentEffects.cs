namespace Arcana
{
    using global::System;
    using global::System.Collections.Generic;
    using global::System.Reflection;
    using global::Sims3.Gameplay;
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.EventSystem;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Objects;
    using global::Sims3.Gameplay.Objects.FoodObjects;
    using global::Sims3.Gameplay.Objects.Gardening;
    using global::Sims3.Gameplay.Situations;
    using global::Sims3.Gameplay.Skills;
    using global::Sims3.Gameplay.Socializing;
    using global::Sims3.Gameplay.UI;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;

    internal static class EnchantmentEffects
    {
        internal const float FocusAccuracy = 10f;
        internal const float BacklashShift = 0.25f;
        internal const float RegenerationBonus = 0.25f;
        internal const float SkillBonus = 0.25f;
        internal const float HydrationDecay = 0.75f;
        internal const float Radius = 10f;
        internal const float IndefiniteMinutes = OccultMoodlets.Indefinite * 60f;

        private const int Delight = 1, Gloom = 2, Luck = 4, Guest = 8, Temper = 16, Sunproof = 32, ClownObject = 64, ClownNearby = 128, ClownMisery = 256, GhostGlamour = 512, Moonbound = 1024, Together = 2048;
        private const int Homeward = 4096, Tidebound = 8192, SecondChanceMood = 16384, HexProof = 32768, VigorMood = 65536, Ward = 131072, Misfortune = 262144;
        private const int CharmMoodFlags = Homeward | Tidebound | SecondChanceMood | HexProof | VigorMood | Ward | Misfortune;
        private static readonly int[] LeaseFlags = { Delight, Gloom, Luck, Guest, Temper, Sunproof, GhostGlamour, Moonbound, Together,
            Homeward, Tidebound, SecondChanceMood, HexProof, VigorMood, Ward, Misfortune };
        private static readonly string[] LeaseNames = { "EnchantedDelight", "EnchantedGloom", "EnchantedLuck", "EnchantedGuest", "EnchantedTemper", "EnchantedDaywalker", "EnchantedGhostGlamour", "EnchantedMoonbound", "EnchantedTogether",
            "EnchantedHomeward", "EnchantedTidebound", "EnchantedSecondChance", "EnchantedHexProof", "EnchantedVigor", "EnchantedWard", "EnchantedMisfortune" };

        private static readonly Dictionary<ulong, int> leases = new Dictionary<ulong, int>();
        [PersistableStatic] private static Dictionary<ulong, int> sClownLeases;
        private static readonly Dictionary<ulong, Sim> clownTargets = new Dictionary<ulong, Sim>();
        private static readonly BuffNames ObjectSadness = FairyMoodlets.Id("ClownObject");
        private static readonly BuffNames VisitorSadness = FairyMoodlets.Id("ClownNearby");
        private static readonly BuffNames VisitorMisery = FairyMoodlets.Id("ClownMisery");
        private static readonly Dictionary<ulong, KeyValuePair<Motive, KeyValuePair<MotiveTuning, MotiveTuning>>> hydration
            = new Dictionary<ulong, KeyValuePair<Motive, KeyValuePair<MotiveTuning, MotiveTuning>>>();
        private static readonly Dictionary<ulong, KeyValuePair<Motive, KeyValuePair<MotiveTuning, MotiveTuning>>> vigor
            = new Dictionary<ulong, KeyValuePair<Motive, KeyValuePair<MotiveTuning, MotiveTuning>>>();
        private static readonly Dictionary<ulong, VisitSituation> guests = new Dictionary<ulong, VisitSituation>();
        private static readonly Dictionary<ulong, long> pulses = new Dictionary<ulong, long>();

        // Legacy world-owned Quick Study records: read-only evidence for migration.
        // Keep the serialized identity; new ownership is carried by SpellKnowledgeSkill.
        [PersistableStatic] private static Dictionary<ulong, List<ulong>> sStudy = new Dictionary<ulong, List<ulong>>();
        [PersistableStatic] private static Dictionary<string, AttractionLease> sAttraction = new Dictionary<string, AttractionLease>();

        internal static CastingRules ModifyRules(Sim sim, CastingRules rules)
        {
            if (sim == null || sim.SimDescription == null || !EnchantmentRuntime.HasContext) return rules;
            if (MagicSuppression.OnLot(sim.LotCurrent))
            {
                // Bane silences every other enchantment; the journal shows the symbolic modifiers.
                rules.Suppressed = true;
                rules.EnchantAccuracy = EnchantmentTuning.BaneAccuracy;
                rules.EnchantRegeneration = EnchantmentTuning.BaneRegeneration;
                return rules;
            }
            if (EnchantmentRuntime.Carried(sim, "inventory_focus") != null) rules.EnchantAccuracy += FocusAccuracy;
            if (EnchantmentRuntime.Carried(sim, "inventory_misfortune") != null) rules.EnchantBacklash += BacklashShift;
            if (EnchantmentRuntime.Carried(sim, "inventory_steadiness") != null) rules.EnchantBacklash -= BacklashShift;
            if (EnchantmentRuntime.Carried(sim, "inventory_wellspring") != null) rules.EnchantRegeneration += RegenerationBonus;
            if (Near(sim, "household_bottomless_well")) rules.EnchantRegeneration += RegenerationBonus;
            return rules;
        }

        internal static bool Resists(Sim actor, Sim target, object cast)
        {
            return HexWard.Resists(actor, target, cast);
        }

        private static bool Close(GameObject first, GameObject second)
        {
            return first.RoomId == second.RoomId && second.GetDistanceToObjectSquared(first) <= Radius * Radius;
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
                Dictionary<ulong, EnchantmentRecord> charms = EnchantmentRuntime.HasLinkCharms ? EnchantmentRuntime.LinkCarriers(sims) : null;
                Dictionary<ulong, Sim> partners = charms == null ? null : SharedPower.Pair(charms);
                foreach (ulong id in new List<ulong>(EnchantmentRuntime.Carriers))
                    Carrier(id, wanted, seen, partners != null && partners.ContainsKey(id));
                foreach (List<EnchantmentRecord> lot in new List<List<EnchantmentRecord>>(EnchantmentRuntime.Placed.Values)) Placed(lot, wanted, seen);
                // Never revoke indefinite leases from a partially collected source set after a failed pulse.
                Lease(wanted, seen);
                ReconcileLinkAndBane(sims, charms, partners);
                foreach (Sim sim in sims) ReconcileStudy(sim);
                Restore(seen);
                RefreshAttraction(seen);
                EnchantmentNative.Pulse(seen);
            }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.Report("Enchantment effects", error); }
            finally { EnchantedGhostPresentation.EndPulse(); }
        }

        internal static void PulseClownMood()
        {
            if ((sClownLeases == null || sClownLeases.Count == 0) && EnchantmentRuntime.VisitorLots.Count == 0) return;
            try
            {
                Dictionary<ulong, int> wanted = null;
                Dictionary<ulong, Sim> seen = null;
                Sim clown = SupernaturalVisitors.ActiveClown();
                foreach (KeyValuePair<ulong, List<EnchantmentRecord>> entry in EnchantmentRuntime.VisitorLots)
                {
                    Lot lot = null;
                    List<GameObject> sources = null;
                    foreach (EnchantmentRecord record in entry.Value)
                    {
                        if (record.Recipe != SupernaturalVisitors.Clown || !EnchantmentRuntime.IsLive(record)) continue;
                        GameObject obj = EnchantmentRuntime.Resolve(record);
                        if (!EnchantmentRuntime.IsPlaced(obj) || obj.LotCurrent.LotId != entry.Key) continue;
                        if (sources == null)
                        {
                            lot = obj.LotCurrent;
                            if (EnchantmentRuntime.BaneOn(lot)) break;
                            sources = new List<GameObject>();
                        }
                        sources.Add(obj);
                    }
                    if (sources == null) continue;
                    if (wanted == null)
                    {
                        wanted = new Dictionary<ulong, int>();
                        seen = new Dictionary<ulong, Sim>();
                    }
                    bool visiting = clown != null && clown.LotCurrent == lot;
                    if (visiting) Want(wanted, seen, clown, ClownMisery);
                    foreach (Sim sim in lot.GetSims())
                    {
                        if (sim == clown || !ClownMoodEligible(sim) || sim.LotCurrent != lot
                            || (clown == null && SupernaturalVisitors.CanDirectClown(sim))) continue;
                        if (visiting) Want(wanted, seen, sim, ClownNearby);
                        foreach (GameObject source in sources)
                        {
                            if (source.RoomId != sim.RoomId) continue;
                            // Room zero is outdoors, not a single enclosed room.
                            if (source.RoomId == 0 && sim.GetDistanceToObjectSquared(source)
                                > SupernaturalVisitorRules.SadRadius * SupernaturalVisitorRules.SadRadius) continue;
                            Want(wanted, seen, sim, ClownObject);
                            break;
                        }
                    }
                }
                if (sClownLeases == null)
                {
                    if (wanted == null || wanted.Count == 0) return;
                    sClownLeases = WorldStateOwnership.Own("clownMood", new Dictionary<ulong, int>());
                }
                List<ulong> expired = null;
                foreach (ulong id in sClownLeases.Keys)
                {
                    if (wanted != null && wanted.ContainsKey(id)) continue;
                    if (expired == null) expired = new List<ulong>();
                    expired.Add(id);
                }
                if (expired != null) foreach (ulong id in expired)
                {
                    Sim target;
                    if (clownTargets.TryGetValue(id, out target) && target != null && !target.HasBeenDestroyed
                        && target.SimDescription != null && target.SimDescription.SimDescriptionId == id) ApplyClownMood(target, 0);
                    clownTargets.Remove(id);
                    sClownLeases.Remove(id);
                }
                if (wanted == null) return;
                foreach (KeyValuePair<ulong, int> entry in wanted)
                {
                    Sim sim = seen[entry.Key];
                    int prior;
                    if (!sClownLeases.TryGetValue(entry.Key, out prior) || prior != entry.Value)
                        sClownLeases[entry.Key] = entry.Value;
                    Sim priorTarget;
                    if (!clownTargets.TryGetValue(entry.Key, out priorTarget) || priorTarget != sim) clownTargets[entry.Key] = sim;
                    ApplyClownMood(sim, entry.Value);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Tragic Clown moodlets", error); }
        }

        private static bool ClownMoodEligible(Sim sim)
        {
            return sim != null && !sim.HasBeenDestroyed && sim.InWorld && sim.SimDescription != null
                && sim.SimDescription.IsHuman && sim.BuffManager != null;
        }

        private static void ApplyClownMood(Sim sim, int wanted)
        {
            if (sim.BuffManager == null) return;
            ApplyClownBuff(sim, ObjectSadness, (wanted & ClownObject) != 0);
            ApplyClownBuff(sim, VisitorSadness, (wanted & ClownNearby) != 0);
            ApplyClownBuff(sim, VisitorMisery, (wanted & ClownMisery) != 0);
        }

        private static void ApplyClownBuff(Sim sim, BuffNames id, bool wanted)
        {
            BuffInstance instance = sim.BuffManager.GetElement(id);
            if (!wanted)
            {
                if (instance != null && instance.BuffOrigin == FairyMoodlets.Source(id)) sim.BuffManager.RemoveElement(id);
            }
            else if (instance == null || (instance.BuffOrigin == FairyMoodlets.Source(id) && instance.TimeoutCount != -1f))
                FairyMoodlets.Give(sim, id, -1f);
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

        private static void Carrier(ulong id, Dictionary<ulong, int> wanted, Dictionary<ulong, Sim> seen, bool linked)
        {
            Sim sim = SimFor(id);
            if (sim == null || MagicSuppression.OnLot(sim.LotCurrent)) return;
            seen[id] = sim;
            EnchantmentRecord infusion = EnchantmentRuntime.Carried(sim, "inventory_infused_emotions");
            if (infusion != null && sim.SimDescription.IsHuman) Want(wanted, seen, sim, infusion.Emotion < 0 ? Gloom : Delight);
            if (EnchantmentRuntime.Carried(sim, "inventory_good_fortune") != null) Want(wanted, seen, sim, Luck);
            if (DaywalkerEligible(sim)) Want(wanted, seen, sim, Sunproof);
            if (EnchantedGhostPresentation.Eligible(sim)) Want(wanted, seen, sim, GhostGlamour);
            if (MoonboundWatch.Carrier(sim)) Want(wanted, seen, sim, Moonbound);
            if (linked) Want(wanted, seen, sim, Together);
            int charmMood = CharmMoodlets(sim);
            if (charmMood != 0) Want(wanted, seen, sim, charmMood);
            Hydrate(sim, EnchantmentRuntime.Carried(sim, "inventory_tidebound") != null && sim.SimDescription.IsMermaid);
            Energize(sim, EnchantmentRuntime.Carried(sim, EnchantmentTuning.Vigor) != null);
            Ghostly(sim, EnchantmentRuntime.Carried(sim, "inventory_looking_lively") != null && sim.SimDescription.IsGhost);
        }

        private static int CharmMoodlets(Sim sim)
        {
            if (sim == null || sim.SimDescription == null || MagicSuppression.OnLot(sim.LotCurrent)) return 0;
            int flags = 0;
            if (EnchantmentRuntime.Carried(sim, "inventory_homeward") != null) flags |= Homeward;
            if (sim.SimDescription.IsMermaid && EnchantmentRuntime.Carried(sim, "inventory_tidebound") != null) flags |= Tidebound;
            if (EnchantmentRuntime.Carried(sim, EnchantmentTuning.SecondChance) != null) flags |= SecondChanceMood;
            if (EnchantmentRuntime.Carried(sim, EnchantmentTuning.HexProof) != null) flags |= HexProof;
            if (EnchantmentRuntime.Carried(sim, EnchantmentTuning.Vigor) != null) flags |= VigorMood;
            if (MagicCasters.IsCaster(sim))
            {
                if (EnchantmentRuntime.Carried(sim, "inventory_steadiness") != null) flags |= Ward;
                if (EnchantmentRuntime.Carried(sim, "inventory_misfortune") != null) flags |= Misfortune;
            }
            return flags;
        }

        private static void Placed(List<EnchantmentRecord> records, Dictionary<ulong, int> wanted, Dictionary<ulong, Sim> seen)
        {
            Plant[] plants = null;
            Lot garden = null;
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
                        if (garden != obj.LotCurrent)
                        {
                            garden = obj.LotCurrent;
                            plants = garden.GetObjects<Plant>();
                        }
                        foreach (Plant plant in plants)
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
                int flag = LeaseFlags[i];
                if (flag == Sunproof)
                {
                    ReconcileDaywalker(sim);
                    continue;
                }
                BuffNames buff = FairyMoodlets.Id(LeaseNames[i]);
                BuffInstance instance = sim.BuffManager.GetElement(buff);
                if ((current & flag) == 0)
                {
                    if (instance != null && instance.BuffOrigin == FairyMoodlets.Source(buff)) sim.BuffManager.RemoveElement(buff);
                    continue;
                }

                if (instance == null || (instance.BuffOrigin == FairyMoodlets.Source(buff) && (instance.TimeoutCount >= 0f
                    || (flag == Luck && FairyMoodlets.NeedsLuckIcon(instance))
                    || ((flag & CharmMoodFlags) != 0 && FairyMoodlets.NeedsUpdatedIcon(buff, instance)))))
                    FairyMoodlets.Give(sim, buff, IndefiniteMinutes);
            }
        }

        private static bool DaywalkerEligible(Sim sim)
        {
            return sim != null && !sim.HasBeenDestroyed && sim.InWorld && sim.SimDescription != null
                && sim.SimDescription.IsVampire && sim.BuffManager != null
                && EnchantmentRuntime.Carried(sim, EnchantmentTuning.Daywalker) != null;
        }

        internal static void ReconcileDaywalker(Sim sim)
        {
            if (sim == null || sim.HasBeenDestroyed || sim.SimDescription == null || sim.BuffManager == null) return;
            BuffNames id = FairyMoodlets.Id("EnchantedDaywalker");
            BuffInstance instance = sim.BuffManager.GetElement(id);
            if (!DaywalkerEligible(sim))
            {
                if (instance != null && instance.BuffOrigin == FairyMoodlets.Source(id))
                {
                    sim.BuffManager.RemoveElement(id);
                    if (ArcanaEvents.On) ArcanaEvents.Write("enchant", "daywalker.removed", 0L, "sim", ArcanaEvents.Who(sim));
                }
                DaywalkerSun.RemoveLegacy(sim);
                return;
            }

            if (instance == null || (instance.BuffOrigin == FairyMoodlets.Source(id)
                && (instance.TimeoutCount >= 0f || !(instance.mBuff is BuffEnchantedDaywalker) || FairyMoodlets.NeedsUpdatedIcon(id, instance))))
            {
                BuffInstance template;
                if (!BuffManager.BuffDictionary.TryGetValue((ulong)id, out template) || template == null || !(template.mBuff is BuffEnchantedDaywalker))
                {
                    JournalBootstrap.ReportOnce("Daywalker protection", new InvalidOperationException("Daywalker protective moodlet definition is unavailable."));
                    return;
                }
                FairyMoodlets.Give(sim, id, IndefiniteMinutes);
                instance = sim.BuffManager.GetElement(id);
                if (instance != null && instance.mBuff is BuffEnchantedDaywalker && ArcanaEvents.On)
                    ArcanaEvents.Write("enchant", "daywalker.applied", 0L, "sim", ArcanaEvents.Who(sim));
            }
            if (instance == null || !(instance.mBuff is BuffEnchantedDaywalker))
            {
                JournalBootstrap.ReportOnce("Daywalker protection", new InvalidOperationException("Daywalker protective buff was not installed."));
                return;
            }
            DaywalkerSun.RemoveLegacy(sim);
            // Install the blocking buff before clearing sunlight effects and their pending entries.
            sim.BuffManager.RemoveElement(BuffNames.HeatingUp);
            sim.BuffManager.RemoveElement(BuffNames.TooMuchSun);
        }

        private static void ReconcilePresentation(Sim sim, bool linked)
        {
            if (sim == null || sim.HasBeenDestroyed || sim.SimDescription == null || !sim.InWorld || sim.SimDescription.CreatedSim != sim) return;
            ulong id = sim.SimDescription.SimDescriptionId;
            ReconcileDaywalker(sim);
            TrackPresentation(id, sim, linked);
            EnchantedGhostPresentation.Reconcile(sim);
        }

        private const int PresentationFlags = Sunproof | GhostGlamour | Moonbound | Together;

        private static void TrackPresentation(ulong id, Sim sim, bool linked)
        {
            int flags;
            leases.TryGetValue(id, out flags);
            flags &= ~PresentationFlags;
            if (sim != null)
            {
                if (DaywalkerEligible(sim)) flags |= Sunproof;
                if (EnchantedGhostPresentation.Eligible(sim)) flags |= GhostGlamour;
                if (MoonboundWatch.Carrier(sim)) flags |= Moonbound;
                if (linked) flags |= Together;
                SyncPresentationMoodlet(sim, "EnchantedGhostGlamour", (flags & GhostGlamour) != 0);
                SyncPresentationMoodlet(sim, "EnchantedMoonbound", (flags & Moonbound) != 0);
                SyncPresentationMoodlet(sim, "EnchantedTogether", (flags & Together) != 0);
            }
            if (flags == 0) leases.Remove(id); else leases[id] = flags;
        }

        internal static void ReconcileLinkAndBane(Sim[] sims)
        {
            Dictionary<ulong, EnchantmentRecord> charms = EnchantmentRuntime.LinkCarriers(sims);
            ReconcileLinkAndBane(sims, charms, SharedPower.Pair(charms));
        }

        private static void ReconcileLinkAndBane(Sim[] sims, Dictionary<ulong, EnchantmentRecord> charms,
            Dictionary<ulong, Sim> partners)
        {
            foreach (Sim sim in sims)
            {
                if (sim == null || sim.HasBeenDestroyed || sim.SimDescription == null || sim.BuffManager == null) continue;
                ulong id = sim.SimDescription.SimDescriptionId;
                bool carries = charms != null && charms.ContainsKey(id);
                Sim partner = null;
                if (carries) partners.TryGetValue(id, out partner);
                if (ArcanaEvents.On) ArcanaEvents.Link(sim, partner, carries);
                if (carries || sim.BuffManager.HasElement(FairyMoodlets.Id("EnchantedTogether")))
                    SyncPresentationMoodlet(sim, "EnchantedTogether", partner != null);
                ReconcileBane(sim);
            }
        }

        private static void ReconcileBane(Sim sim)
        {
            bool occult = sim.SimDescription.IsGhost || (sim.OccultManager != null && sim.OccultManager.HasAnyOccultType());
            SyncPresentationMoodlet(sim, "EnchantedBane", occult && MagicSuppression.OnLot(sim.LotCurrent));
        }

        private static void SyncPresentationMoodlet(Sim sim, string name, bool active)
        {
            if (sim.BuffManager == null) return;
            BuffNames buff = FairyMoodlets.Id(name);
            BuffInstance instance = sim.BuffManager.GetElement(buff);
            if (active)
            {
                if (instance == null || instance.TimeoutCount >= 0f || FairyMoodlets.NeedsUpdatedIcon(buff, instance))
                    FairyMoodlets.Give(sim, buff, IndefiniteMinutes);
            }
            else if (instance != null) sim.BuffManager.RemoveElement(buff);
        }

        internal static void ReconcilePresentationCarriers(List<ulong> carriers)
        {
            if (carriers.Count == 0 && leases.Count == 0 && !EnchantedGhostPresentation.HasActive) return;
            Dictionary<ulong, bool> ids = new Dictionary<ulong, bool>();
            foreach (ulong id in carriers) ids[id] = true;
            foreach (KeyValuePair<ulong, int> lease in leases)
                if ((lease.Value & PresentationFlags) != 0) ids[lease.Key] = true;
            if (EnchantedGhostPresentation.HasActive)
                foreach (ulong id in EnchantedGhostPresentation.ActiveIds) ids[id] = true;
            if (ids.Count == 0) return;
            Dictionary<ulong, Sim> partners = EnchantmentRuntime.HasLinkCharms
                ? SharedPower.Pair(EnchantmentRuntime.LinkCarriers(null)) : null;
            foreach (ulong id in ids.Keys)
            {
                try
                {
                    Sim sim = SimFor(id);
                    if (sim != null) ReconcilePresentation(sim, partners != null && partners.ContainsKey(id));
                    else
                    {
                        TrackPresentation(id, null, false);
                        EnchantedGhostPresentation.Forget(id);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception error) { JournalBootstrap.ReportOnce("Enchantment presentation reconciliation", error); }
            }
        }

        internal static void RestoreMoodlets(Sim[] sims)
        {
            Dictionary<ulong, Sim> partners = EnchantmentRuntime.HasLinkCharms
                ? SharedPower.Pair(EnchantmentRuntime.LinkCarriers(sims)) : null;
            foreach (Sim sim in sims)
                ReconcileSavedMoodlets(sim, partners != null && sim != null && sim.SimDescription != null
                    && partners.ContainsKey(sim.SimDescription.SimDescriptionId));
        }

        internal static void ReconcileSavedMoodlets(Sim sim, bool linked)
        {
            if (sim == null || sim.HasBeenDestroyed || sim.SimDescription == null || sim.BuffManager == null) return;
            ulong id = sim.SimDescription.SimDescriptionId;
            int wanted;
            if (sClownLeases == null || !sClownLeases.TryGetValue(id, out wanted)) wanted = 0;
            if (wanted != 0) clownTargets[id] = sim;
            ApplyClownMood(sim, wanted);
            TrackPresentation(id, sim, linked);
            leases.TryGetValue(id, out wanted);
            wanted = (wanted & ~CharmMoodFlags) | CharmMoodlets(sim);
            if (wanted == 0) leases.Remove(id); else leases[id] = wanted;
            Apply(sim, 0, wanted);
            ReconcileBane(sim);
        }

        private static List<ulong> LegacyStudy(SimDescription owner)
        {
            List<ulong> legacy;
            return owner != null && sStudy != null && sStudy.TryGetValue(owner.SimDescriptionId, out legacy) ? legacy : null;
        }

        internal static void InitializeNewStudyRecord(SimDescription owner, SpellKnowledgeSkill state)
        {
            if (state.QuickStudyStatus == 0 && LegacyStudy(owner) == null) state.QuickStudyStatus = 1;
        }

        internal static bool HasStudySnapshot(SpellKnowledgeSkill state)
        {
            foreach (string value in state.EnchantmentCarried)
            {
                EnchantmentRecord record = EnchantmentRecord.Decode(value);
                if (record != null && record.Recipe == "inventory_quick_study") return true;
            }
            return false;
        }

        private static void EnsureStudyOwnership(SimDescription owner, SpellKnowledgeSkill state, bool active)
        {
            if (state.QuickStudyStatus != 0 && state.QuickStudyStatus != 3) return;
            List<ulong> legacy = LegacyStudy(owner);
            bool travelling = owner != null && GameStates.TravelerIds != null && GameStates.TravelerIds.Contains(owner.SimDescriptionId);
            // Old imported totals do not identify which world's bonus travelled; leave uncertain
            // contributions alone.
            bool evidence = active || legacy != null || HasStudySnapshot(state);
            if ((state.QuickStudyStatus == 3 || travelling) && evidence)
            {
                state.QuickStudyStatus = 2;
                return;
            }
            if (legacy != null)
                foreach (ulong guid in legacy)
                {
                    // Old native exports truncated custom IDs. Do not subtract at
                    // a potentially unrelated key or assume the high-key bonus survived.
                    List<ulong> list = guid <= ushort.MaxValue ? state.QuickStudyOwned : state.QuickStudyExcluded;
                    if (!list.Contains(guid)) list.Add(guid);
                }
            state.QuickStudyStatus = 1;
        }

        internal static void PrepareStudyExport(SimDescription owner, SpellKnowledgeSkill state)
        {
            if (owner == null || owner.SkillManager == null) return;
            EnsureStudyOwnership(owner, state, HasStudySnapshot(state));
            if (state.QuickStudyStatus != 1) return;
            // Native export truncates skill IDs to 16 bits; remove Arcana's high-ID bonuses first and
            // restore them on upkeep.
            List<ulong> owned = state.QuickStudyOwned;
            for (int i = owned.Count - 1; i >= 0; i--)
            {
                if (owned[i] <= ushort.MaxValue) continue;
                owner.SkillManager.SubtractFromSkillGainModifier((SkillNames)owned[i], SkillBonus);
                owned.RemoveAt(i);
            }
        }

        private static void Study(Sim sim, bool active)
        {
            if (sim == null || sim.HasBeenDestroyed || !sim.InWorld || sim.SimDescription == null || sim.SkillManager == null) return;
            SimDescription owner = sim.SimDescription;
            SpellKnowledgeSkill state = SpellKnowledge.Read(owner, false);
            if (state == null)
            {
                if (!active && LegacyStudy(owner) == null) return;
                state = SpellKnowledge.Read(owner, true);
                if (state == null) return;
            }
            EnsureStudyOwnership(owner, state, active);
            if (state.QuickStudyStatus != 1)
            {
                if (active || LegacyStudy(owner) != null)
                    JournalBootstrap.ReportOnce("Quick Study legacy ownership", new InvalidOperationException("Old travelling skill modifiers cannot be attributed safely; no Quick Study modifiers were changed for this Sim."));
                return;
            }
            if (state.QuickStudyExcluded.Count > 0 && active)
                JournalBootstrap.ReportOnce("Quick Study legacy custom skills", new InvalidOperationException("Old custom-skill modifier ownership is ambiguous; affected IDs were left unchanged."));
            List<ulong> applied = state.QuickStudyOwned;
            if (!active)
            {
                for (int i = applied.Count - 1; i >= 0; i--)
                {
                    sim.SkillManager.SubtractFromSkillGainModifier((SkillNames)applied[i], SkillBonus);
                    applied.RemoveAt(i);
                }
                return;
            }
            foreach (Skill skill in SkillManager.SkillDictionary)
            {
                ulong guid = (ulong)skill.Guid;
                if (applied.Contains(guid) || state.QuickStudyExcluded.Contains(guid)) continue;
                sim.SkillManager.AddToSkillGainModifier(skill.Guid, SkillBonus);
                applied.Add(guid);
            }
        }

        internal static void ReconcileStudy(Sim sim)
        {
            try { Study(sim, EnchantmentRuntime.Carried(sim, "inventory_quick_study") != null); }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Quick Study reconciliation", error); }
        }

        private static void Hydrate(Sim sim, bool active)
        {
            ScaleMotive(hydration, sim, CommodityKind.MermaidDermalHydration, HydrationDecay, active);
        }

        // Enchanted Vigor: a per-Sim copy of the Energy tuning loses Energy more slowly.
        private static void Energize(Sim sim, bool active)
        {
            ScaleMotive(vigor, sim, CommodityKind.Energy, EnchantmentTuning.VigorFatigueFactor, active);
        }

        private static void ScaleMotive(Dictionary<ulong, KeyValuePair<Motive, KeyValuePair<MotiveTuning, MotiveTuning>>> leases,
            Sim sim, CommodityKind kind, float factor, bool active)
        {
            ulong id = sim.SimDescription.SimDescriptionId;
            KeyValuePair<Motive, KeyValuePair<MotiveTuning, MotiveTuning>> old;
            bool had = leases.TryGetValue(id, out old);
            Motive motive = sim.Motives == null ? null : sim.Motives.GetMotive(kind);
            if (had && (!active || old.Key != motive || motive.Tuning != old.Value.Value))
            {
                if (old.Key != null && old.Key.Tuning == old.Value.Value) old.Key.Tuning = old.Value.Key;
                leases.Remove(id);
                had = false;
            }
            if (!active || had || motive == null || motive.Tuning == null) return;
            MotiveTuning original = motive.Tuning;
            MotiveTuning slower = MotiveDecay.Scaled(original, factor);
            if (slower == null) return;
            motive.Tuning = slower;
            leases[id] = new KeyValuePair<Motive, KeyValuePair<MotiveTuning, MotiveTuning>>(motive, new KeyValuePair<MotiveTuning, MotiveTuning>(original, slower));
        }

        private static void Ghostly(Sim sim, bool active)
        {
            if (active) EnchantedGhostPresentation.Apply(sim);
            else EnchantedGhostPresentation.Restore(sim);
        }

        private static void Restore(Dictionary<ulong, Sim> seen)
        {
            foreach (ulong id in new List<ulong>(hydration.Keys))
            {
                if (seen.ContainsKey(id) && EnchantmentRuntime.Carried(seen[id], "inventory_tidebound") != null) continue;
                Sim sim = SimFor(id);
                if (sim != null) Hydrate(sim, false);
                else hydration.Remove(id);
            }
            foreach (ulong id in new List<ulong>(vigor.Keys))
            {
                if (seen.ContainsKey(id) && EnchantmentRuntime.Carried(seen[id], EnchantmentTuning.Vigor) != null) continue;
                Sim sim = SimFor(id);
                if (sim != null) Energize(sim, false);
                else vigor.Remove(id);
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

        private static void RefreshAttraction(Dictionary<ulong, Sim> seen)
        {
            if (sAttraction == null) sAttraction = WorldStateOwnership.Own("attraction", new Dictionary<string, AttractionLease>());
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
                SimDescription first = SimDescription.Find(lease.A), second = SimDescription.Find(lease.B);
                if (first == null || second == null) continue;
                Relationship relationship = Relationship.Get(first, second, false);
                if (relationship != null && relationship.AttractionScore == lease.Applied) relationship.AttractionScore = lease.Original;
                sAttraction.Remove(key);
            }
        }

        internal static void Released(EnchantmentRecord record)
        {
            EnchantmentText.Forget(record.Id);
        }

        internal static ListenerAction OnHarvest(Event args)
        {
            HarvestEvent harvest = args as HarvestEvent;
            GameObject plant = args.TargetObject as GameObject;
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

        internal static ListenerAction OnDream(Event args)
        {
            DreamEvent dream = args as DreamEvent;
            Sim sim = args.Actor as Sim;
            if (dream != null && dream.IsFullfilled && dream.ActiveDreamNode != null && sim != null
                && EnchantmentRuntime.Carried(sim, "inventory_dream_big") != null)
                sim.SimDescription.IncrementLifetimeHappiness(dream.ActiveDreamNode.AchievementPoints * 0.25f);
            return ListenerAction.Keep;
        }

        internal static ListenerAction OnBuff(Event args)
        {
            Sim sim = args.Actor as Sim;
            if (sim == null || sim.HasBeenDestroyed || sim.SimDescription == null || sim.BuffManager == null) return ListenerAction.Keep;
            if (DaywalkerEligible(sim) && (sim.BuffManager.HasElement(BuffNames.HeatingUp) || sim.BuffManager.HasElement(BuffNames.TooMuchSun)))
                JournalBootstrap.RunLater(delegate
                {
                    if (sim.HasBeenDestroyed || !sim.InWorld || sim.SimDescription == null || sim.SimDescription.CreatedSim != sim) return;
                    ReconcileDaywalker(sim);
                });
            if (!EnchantmentRuntime.HasContext) return ListenerAction.Keep;
            try { EnchantmentNative.OnBuff(sim, args); }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Enchantment buff reactions", error); }
            return ListenerAction.Keep;
        }

        internal static void Clear()
        {
            try
            {
                foreach (KeyValuePair<Motive, KeyValuePair<MotiveTuning, MotiveTuning>> item in hydration.Values)
                    if (item.Key != null && item.Key.Tuning == item.Value.Value) item.Key.Tuning = item.Value.Key;
                foreach (KeyValuePair<Motive, KeyValuePair<MotiveTuning, MotiveTuning>> item in vigor.Values)
                    if (item.Key != null && item.Key.Tuning == item.Value.Value) item.Key.Tuning = item.Value.Key;
                foreach (KeyValuePair<ulong, VisitSituation> guest in guests)
                {
                    Sim sim = SimFor(guest.Key);
                    if (sim != null && guest.Value != null && VisitSituation.FindVisitSituationInvolvingGuest(sim) == guest.Value)
                        guest.Value.AllowedToStayOver = false;
                }
            }
            finally
            {
                hydration.Clear();
                vigor.Clear();
                clownTargets.Clear();
                guests.Clear();
                leases.Clear();
                pulses.Clear();
                EnchantmentText.Clear();
                EnchantedGhostPresentation.Clear();
            }
        }

        internal static void ReconcileWorld(bool transitioning)
        {
            WorldStateOwnership.Reconcile("study", ref sStudy, transitioning);
            clownTargets.Clear();
            WorldStateOwnership.Reconcile("clownMood", ref sClownLeases, transitioning);
            WorldStateOwnership.Reconcile("attraction", ref sAttraction, transitioning);
        }

        internal static void ClearSaved()
        {
            sStudy = null;
            sAttraction = null;
            clownTargets.Clear();
            sClownLeases = null;
        }
    }

    [Persistable]
    internal sealed class AttractionLease
    {
        internal ulong A, B;
        internal float Original, Applied;

        internal static string Key(ulong first, ulong second)
        {
            return Math.Min(first, second).ToString(System.Globalization.CultureInfo.InvariantCulture) + ":"
                + Math.Max(first, second).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    public sealed class EnchantedHomeward : Interaction<Sim, Sim>
    {
        public static readonly Definition Singleton = new Definition();
        private const string Timer = "enchant.homeward";

        internal static void Install(Sim sim)
        {
            if (sim == null || sim.HasBeenDestroyed) return;
            // Self interactions are displayed from SoloInteractions. Remove the old duplicate.
            if (sim.Interactions != null)
                sim.Interactions.RemoveAll(delegate(InteractionObjectPair pair)
                { return pair != null && pair.InteractionDefinition is Definition; });
            if (sim.SoloInteractions != null && !EnchantObject.Has(sim.SoloInteractions, Singleton))
                sim.AddSoloInteraction(Singleton);
        }

        internal static string Blocked(Sim sim)
        {
            if (sim == null || sim.SimDescription == null || sim.InteractionQueue == null) return "";
            if (!EnchantmentRuntime.HoldsHomeward(sim, null)) return "";
            if (sim.LotHome == null) return JournalText.Get("Arcana.Enchant.Homeward.NoHome");
            if (sim.LotCurrent == sim.LotHome) return JournalText.Get("Arcana.Enchant.Homeward.AlreadyHome");
            if (MagicSuppression.OnLot(sim.LotCurrent) || MagicSuppression.OnLot(sim.LotHome))
                return JournalText.Get("Arcana.Fairy.Cast.Suppressed");
            SpellKnowledgeSkill state = SpellKnowledge.Read(sim.SimDescription, false);
            long ready = state == null ? 0L : state.Timer(Timer);
            return ready > SimClock.CurrentTicks ? JournalText.Format("Arcana.Enchant.Homeward.Cooldown", FairyAbilityRules.TimeLeft(ready - SimClock.CurrentTicks)) : null;
        }

        protected override bool Run()
        {
            if (Actor != Target || Blocked(Actor) != null) return false;
            Lot home = Actor.LotHome;
            SpellKnowledgeSkill state = SpellKnowledge.Read(Actor.SimDescription, true);
            if (state == null || !Actor.CaregiverCheck()) return false;
            long correlation = ArcanaEvents.On ? ArcanaEvents.NewId() : 0L;
            Vector3 position;
            if (!FindArrival(home, out position))
            {
                EnchantmentNative.Tell(Actor, JournalText.Get("Arcana.Enchant.Homeward.NoArrival"));
                if (ArcanaEvents.On) ArcanaEvents.Write("enchant", "homeward.noArrival", correlation, "sim", ArcanaEvents.Who(Actor));
                return false;
            }
            if (Blocked(Actor) != null || Actor.LotHome != home) return false;
            StandardEntry();
            try
            {
                Terrain.Teleport(Actor, position, null, true, false, false, false, false);
                bool arrived = LotManager.GetLotAtPoint(Actor.Position) == home;
                if (arrived) state.SetTimer(Timer, SimClock.CurrentTicks + SimClock.ConvertToTicks(24f, TimeUnit.Hours));
                else EnchantmentNative.Tell(Actor, JournalText.Get("Arcana.Enchant.Homeward.NoArrival"));
                if (ArcanaEvents.On) ArcanaEvents.Write("enchant", "homeward.arrival", correlation, "sim", ArcanaEvents.Who(Actor), "arrived", arrived);
                return arrived;
            }
            finally { StandardExit(); }
        }

        private bool FindArrival(Lot home, out Vector3 position)
        {
            List<Vector3> seeds = new List<Vector3>();
            foreach (Mailbox mailbox in home.GetObjects<Mailbox>())
                if (mailbox != null && mailbox.InWorld && !mailbox.HasBeenDestroyed) seeds.Add(mailbox.Position + mailbox.ForwardVector * 1.5f);
            for (int i = 0; i < 5; i++) seeds.Add(home.GetRandomPosition(true, false));
            foreach (Vector3 seed in seeds)
            {
                if (seed == Vector3.Invalid) continue;
                World.FindGoodLocationParams search = new World.FindGoodLocationParams(World.SnapToFloor(seed));
                search.MaximumSearchRadius = 4f;
                Vector3 facing;
                if (World.FindGoodLocation(Actor.ObjectId, search, out position, out facing)
                    && LotManager.GetLotAtPoint(position) == home && World.GetRoomId(position) == 0) return true;
            }
            position = Vector3.Invalid;
            return false;
        }

        public sealed class Definition : InteractionDefinition<Sim, Sim, EnchantedHomeward>, ISoloInteractionDefinition, IHasTraitIcon, IHasMenuPathIcon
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

    public sealed class EnchantedHomewardObject : ImmediateInteraction<Sim, GameObject>
    {
        public static readonly InteractionDefinition Singleton = new Definition();

        internal static void Install(GameObject obj)
        {
            if (obj != null && !obj.HasBeenDestroyed) EnchantObject.Add(obj, Singleton);
        }

        protected override bool Run()
        {
            if (!EnchantmentRuntime.HoldsHomeward(Actor, Target) || EnchantedHomeward.Blocked(Actor) != null) return false;
            InteractionInstance action = EnchantedHomeward.Singleton.CreateInstance(Actor, Actor, GetPriority(), false, true);
            return action != null && Actor.InteractionQueue.AddNext(action);
        }

        public sealed class Definition : ImmediateInteractionDefinition<Sim, GameObject, EnchantedHomewardObject>, IHasTraitIcon, IHasMenuPathIcon
        {
            protected override string GetInteractionName(Sim actor, GameObject target, InteractionObjectPair pair)
            { return JournalText.Get("Arcana.Enchant.Homeward"); }

            public ResourceKey GetTraitIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }
            public ResourceKey GetPathIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }

            protected override bool Test(Sim actor, GameObject target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                if (autonomous || !EnchantmentRuntime.HoldsHomeward(actor, target)) return false;
                string reason = EnchantedHomeward.Blocked(actor);
                if (reason == null) return true;
                if (reason.Length > 0) tooltip = InteractionInstance.CreateTooltipCallback(reason);
                return false;
            }
        }
    }

    internal static class EnchantedGhostPresentation
    {
        private sealed class Lease
        {
            internal Sim Sim;
            internal Urnstone Grave;
            internal VisualEffect PausedEffect;
            internal ulong Template;
            internal bool RemovedWalk;
            internal bool Pending;
            internal bool Reversing;
            internal bool ShowLiving;
            internal bool NativeRestored;
            internal bool PortraitDirty = true;
            internal ResourceKey Outfit = ResourceKey.kInvalidResourceKey;
            internal int Token;
        }
        private static readonly Dictionary<ulong, Lease> active = new Dictionary<ulong, Lease>();
        private static readonly Dictionary<ulong, Lease> templates = new Dictionary<ulong, Lease>();
        internal static IEnumerable<ulong> ActiveIds { get { return new List<ulong>(active.Keys); } }
        internal static bool HasActive { get { return active.Count != 0; } }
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
            return ValidGhost(sim) && EnchantmentRuntime.Carried(sim, "inventory_looking_lively") != null;
        }

        private static bool ValidGhost(Sim sim)
        {
            return sim != null && !sim.HasBeenDestroyed && sim.InWorld && sim.InteractionQueue != null && sim.SimDescription != null && sim.SimDescription.IsGhost;
        }

        internal static bool Pending(Sim sim, int token)
        {
            Lease lease;
            return ValidGhost(sim) && !sim.IsDying() && active.TryGetValue(sim.SimDescription.SimDescriptionId, out lease) && lease.Sim == sim && lease.Pending && lease.Token == token && Eligible(sim) != lease.Reversing;
        }

        internal static bool Finish(Sim sim, int token)
        {
            if (!Pending(sim, token)) return false;
            Lease lease = active[sim.SimDescription.SimDescriptionId];
            lease.Pending = false;
            if (lease.Reversing) RestoreNative(sim, lease);
            else Disguise(sim, lease);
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

                    if (current != null && current.CancellableByPlayer) sim.InteractionQueue.CancelInteraction(current, false);
                    if (!sim.InteractionQueue.AddNext(reaction)) Finish(sim, token);
                }
                catch (ResetException) { throw; }
                catch (Exception error) { JournalBootstrap.ReportOnce("Queueing Looking Lively reaction", error); Finish(sim, token); }
            });
        }

        internal static void Apply(Sim sim)
        {
            if (!ValidGhost(sim) || sim.IsDying()) return;
            ulong id = sim.SimDescription.SimDescriptionId;
            Lease lease;
            if (active.TryGetValue(id, out lease) && lease.Sim != sim) Forget(id);
            bool added = !active.TryGetValue(id, out lease);
            if (added)
            {
                lease = new Lease(); lease.Sim = sim; lease.Template = sim.ObjectId.Value;
                active[id] = lease; templates[sim.ObjectId.Value] = lease;
            }
            HookThumbnails();
            if (added && acquisitions.Remove(id))
            {
                lease.Pending = true;
                lease.Token = unchecked(++nextToken);
                QueueReaction(sim, lease);
                return;
            }
            // Reacquisition before a queued reversal commits: retain the existing disguise
            // and invalidate the old interaction without playing another transformation.
            if (lease.Reversing)
            {
                lease.Pending = false;
                lease.Reversing = false;
                lease.NativeRestored = false;
                lease.PortraitDirty = true;
                lease.Token = unchecked(++nextToken);
            }
            if (lease.Pending) return; // The interaction owns the first appearance swap.
            Disguise(sim, lease);
        }

        // Check the actual outfit after its pending swap; the native change event only covers CAS
        // changes.
        private static ResourceKey OutfitKey(Sim sim)
        {
            return Sims3.SimIFace.CAS.CASUtils.GetOutfitInGameObject(sim.ObjectId);
        }

        internal static void Reconcile(Sim sim)
        {
            if (ValidGhost(sim) && sim.IsDying()) return;
            if (!Eligible(sim)) { Restore(sim); return; }
            Lease lease;
            if (!active.TryGetValue(sim.SimDescription.SimDescriptionId, out lease) || lease.Sim != sim || lease.Reversing)
            {
                Apply(sim);
                return;
            }
            if (lease.Pending || sim.IsOutfitPending()) return;
            if (!lease.ShowLiving || lease.PortraitDirty || lease.Outfit != OutfitKey(sim)
                || !hooked || (sim.SimRoutingComponent != null && sim.SimRoutingComponent.IsWalkStyleRequested(Sim.WalkStyle.GhostWalk)))
                Apply(sim);
        }

        // GhostSetup also changes motives and occult state. Pause only the existing visual.
        private static readonly FieldInfo GhostEffect = typeof(Urnstone).GetField("mDeathEffect", BindingFlags.Instance | BindingFlags.NonPublic);

        private static Urnstone GraveFor(Sim sim, Lease lease)
        {
            if (lease.Grave == null || lease.Grave.HasBeenDestroyed || lease.Grave.DeadSimsDescription == null
                || lease.Grave.DeadSimsDescription.SimDescriptionId != sim.SimDescription.SimDescriptionId)
                lease.Grave = Urnstone.FindGhostsGrave(sim);
            return lease.Grave;
        }

        private static void Disguise(Sim sim, Lease lease)
        {
            Urnstone grave = GhostEffect == null ? null : GraveFor(sim, lease);
            if (grave != null && !grave.HasBeenDestroyed)
            {
                VisualEffect effect = GhostEffect.GetValue(grave) as VisualEffect;
                if (effect != null && effect != lease.PausedEffect)
                {
                    effect.Stop(VisualEffect.TransitionType.HardTransition);
                    lease.PausedEffect = effect;
                }
            }
            if (sim.SimRoutingComponent != null && sim.SimRoutingComponent.IsWalkStyleRequested(Sim.WalkStyle.GhostWalk))
            {
                if (sim.UnrequestWalkStyle(Sim.WalkStyle.GhostWalk)) lease.RemovedWalk = true;
            }
            World.ObjectSetGhostState(sim.ObjectId, (uint)SimDescription.DeathType.None, (uint)sim.SimDescription.AgeGenderSpecies);
            ResourceKey outfit = OutfitKey(sim);
            if (!lease.ShowLiving || lease.Outfit != outfit) lease.PortraitDirty = true;
            lease.ShowLiving = true;
            lease.Outfit = outfit;

            if (lease.PortraitDirty && hooked)
            {
                RefreshPortrait(sim);
                lease.PortraitDirty = false;
            }
        }

        internal static void Restore(Sim sim)
        {
            if (sim == null || sim.SimDescription == null) return;
            ulong id = sim.SimDescription.SimDescriptionId;
            Lease lease;
            if (!active.TryGetValue(id, out lease)) return;
            if (!ValidGhost(sim) || lease.Sim != sim) { Forget(id); return; }
            if (sim.IsDying()) return;
            if (Eligible(sim)) return; // Another live charm still protects this Sim.
            if (lease.Pending)
            {
                if (lease.Reversing) return; // Already queued; do not replay on upkeep.
                Forget(id); // Acquisition was cancelled before the body changed.
                return;
            }
            if (lease.Reversing)
            {
                RestoreNative(sim, lease);
                return;
            }
            lease.Pending = true;
            lease.Reversing = true;
            lease.Token = unchecked(++nextToken);
            QueueReaction(sim, lease);
        }

        private static void RestoreNative(Sim sim, Lease lease)
        {
            if (sim == null || sim.SimDescription == null) return;
            ulong id = sim.SimDescription.SimDescriptionId;
            if (sim.HasBeenDestroyed || !sim.SimDescription.IsGhost) { Forget(id); return; }
            if (sim.InteractionQueue == null || sim.IsDying()) return;

            lease.ShowLiving = false;
            lease.PortraitDirty = true;
            if (!lease.NativeRestored)
            {
                try
                {
                    uint style = sim.SimDescription.IsEP11Bot ? 23u : (uint)sim.SimDescription.DeathStyle;
                    World.ObjectSetGhostState(sim.ObjectId, style, (uint)sim.SimDescription.AgeGenderSpecies);
                    Urnstone grave = lease.Grave;
                    if (lease.PausedEffect != null && grave != null && !grave.HasBeenDestroyed &&
                        grave.DeadSimsDescription == sim.SimDescription && GhostEffect.GetValue(grave) == lease.PausedEffect)
                        lease.PausedEffect.Start();
                }
                finally { RestoreWalk(sim, lease); }
                lease.NativeRestored = true;
            }
            RefreshPortrait(sim);
            Forget(id);
        }

        private static void RestoreWalk(Sim sim, Lease lease)
        {
            if (lease.RemovedWalk && sim.SimRoutingComponent != null && !sim.SimRoutingComponent.IsWalkStyleRequested(Sim.WalkStyle.GhostWalk))
                sim.RequestWalkStyle(Sim.WalkStyle.GhostWalk);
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
                // Wrap the verified thumbnail callback so EA's success result survives the multicast
                // event.
                if (nativePrepare == null)
                {
                    MethodInfo method = typeof(ThumbnailHelper).GetMethod("ThumbnailManager_OnPrepareObject", BindingFlags.NonPublic | BindingFlags.Static);
                    nativePrepare = (PrepareThumbnailObject)Delegate.CreateDelegate(typeof(PrepareThumbnailObject), method);
                }
                ThumbnailManager.OnPrepareObject -= nativePrepare;
                ThumbnailManager.OnPrepareObject += Prepare;
                hooked = true;
            }
            catch (ResetException) { throw; }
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
            if (!lease.ShowLiving || lease.Sim == null || lease.Sim.HasBeenDestroyed || lease.Sim.SimDescription == null || !lease.Sim.SimDescription.IsGhost) return prepared;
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
                {
                    try
                    {
                        if (lease.Sim != null && !lease.Sim.HasBeenDestroyed && lease.Sim.SimDescription != null && (!lease.Pending || lease.Reversing)
                            && object.ReferenceEquals(Sims3.Gameplay.GlobalFunctions.ConvertGuidToObject<Sim>(lease.Sim.ObjectId), lease.Sim)) RestoreNative(lease.Sim, lease);
                    }
                    catch (ResetException) { throw; }
                    catch (Exception error) { JournalBootstrap.ReportOnce("Restoring ghost presentation on unload", error); }
                }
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
                    if (Actor.HasExitReason(ExitReason.Default)) return false;
                    bool started = PlayFlash(Flash, Sim.FXJoints.Pelvis);
                    if (!started) started = PlayFlash(FallbackFlash, Sim.FXJoints.Spine0);
                    if (started) Simulator.Sleep(6);
                    if (Actor.HasExitReason(ExitReason.Default) || !EnchantedGhostPresentation.Finish(Actor, Token)) return false;
                }
                else
                {
                    if (!EnchantedGhostPresentation.Finish(Actor, Token)) return false;
                    if (Actor.HasExitReason(ExitReason.Default)) return false;
                    if (!PlayFlash(Flash, Sim.FXJoints.Pelvis))
                        PlayFlash(FallbackFlash, Sim.FXJoints.Spine0);
                }

                if (Actor.SimDescription != null && Actor.SimDescription.TeenOrAbove)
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
                    catch (ResetException) { throw; }
                    catch (Exception error) { JournalBootstrap.ReportOnce("Looking Lively effect cleanup", error); }
                }
            }
        }

        public override void Cleanup()
        {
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

    // Block sunlight buffs before their effects start without borrowing unrelated vampire or potion
    // effects.
    public sealed class BuffEnchantedDaywalker : Buff
    {
        public BuffEnchantedDaywalker(BuffData data) : base(data) { }
        public override bool ShouldBlock(Buff incoming)
        {
            return incoming != null && (incoming.BuffGuid == BuffNames.HeatingUp || incoming.BuffGuid == BuffNames.TooMuchSun)
                || base.ShouldBlock(incoming);
        }
    }

    internal static class EnchantmentSparkles
    {
        private const string Effect = "ep7BuffSparkly_main";
        private const int MaxObjects = 8;
        private sealed class EdgeEffects
        {
            internal VisualEffect Top, Bottom;
            internal Vector3 Position, Forward;
        }
        private static readonly Dictionary<ulong, EdgeEffects> effects = new Dictionary<ulong, EdgeEffects>();
        private static ulong lotId;
        private static int offset;
        private static long nextRotation;

        internal static void Pulse()
        {
            try
            {
                Sim actor = Sim.ActiveActor;
                Lot lot = actor == null ? null : actor.LotCurrent;
                if (!ArcanaSettingsStore.EnchantedObjectSparkles || !GameUtils.IsInstalled(ProductVersion.EP7)
                    || lot == null || lot.IsWorldLot)
                { Clear(); return; }
                if (lotId != lot.LotId) { Clear(); lotId = lot.LotId; }
                List<EnchantmentRecord> records = EnchantmentRuntime.PlacedOn(lot);
                if (records == null || records.Count == 0) { Clear(); return; }
                bool suppressed = EnchantmentRuntime.BaneOn(lot);
                Dictionary<ulong, GameObject> active = new Dictionary<ulong, GameObject>();
                foreach (EnchantmentRecord record in records)
                {
                    if (!EnchantmentRuntime.IsLive(record) || (suppressed && record.Recipe != MagicSuppression.Bane)) continue;
                    GameObject obj = EnchantmentRuntime.Resolve(record);
                    if (obj == null || obj.HasBeenDestroyed || !EnchantmentRuntime.IsPlaced(obj) || obj.LotCurrent != lot) continue;
                    active[obj.ObjectId.Value] = obj;
                }
                if (active.Count == 0) { Clear(); return; }
                List<ulong> ids = new List<ulong>(active.Keys);
                ids.Sort();
                long now = SimClock.CurrentTicks;
                if (ids.Count <= MaxObjects) offset = 0;
                else if (now >= nextRotation)
                {
                    if (nextRotation != 0L) offset = (offset + MaxObjects) % ids.Count;
                    nextRotation = now + SimClock.ConvertToTicks(2f, TimeUnit.Minutes);
                }
                Dictionary<ulong, GameObject> wanted = new Dictionary<ulong, GameObject>();
                for (int i = 0; i < Math.Min(ids.Count, MaxObjects); i++)
                {
                    ulong id = ids[(offset + i) % ids.Count];
                    wanted[id] = active[id];
                }
                foreach (ulong id in new List<ulong>(effects.Keys))
                    if (!wanted.ContainsKey(id)) Remove(id);
                foreach (KeyValuePair<ulong, GameObject> entry in wanted)
                {
                    GameObject obj = entry.Value;
                    EdgeEffects pair;
                    if (effects.TryGetValue(entry.Key, out pair))
                    {
                        if (pair.Position.IsSimilarTo(obj.Position) && pair.Forward.IsSimilarTo(obj.ForwardVector)) continue;
                        Position(pair, obj);
                    }
                    else Add(entry.Key, obj);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception error) { Clear(); JournalBootstrap.ReportOnce("Enchanted object sparkles", error); }
        }

        private static void Position(EdgeEffects pair, GameObject obj)
        {
            BoundingBox bounds = obj.BoundingBox;
            Vector3 center = (bounds.min + bounds.max) * 0.5f;
            Vector3 extent = (bounds.max - bounds.min) * 0.5f;
            pair.Position = obj.Position; pair.Forward = obj.ForwardVector;
            Quaternion rotation = Quaternion.MakeFromForwardVector(pair.Forward);
            // Local Y is height; opposite front corners keep the center clear.
            Vector3 top = center + new Vector3(-extent.x * 0.8f, extent.y * 0.85f, extent.z + 0.06f);
            Vector3 bottom = center + new Vector3(extent.x * 0.8f, -extent.y * 0.85f, extent.z + 0.06f);
            pair.Top.SetPosAndOrient(pair.Position + Quaternion.VRotate(rotation, top), Vector3.UnitX, Vector3.UnitZ);
            pair.Bottom.SetPosAndOrient(pair.Position + Quaternion.VRotate(rotation, bottom), Vector3.UnitX, Vector3.UnitZ);
        }

        private static VisualEffect Create()
        {
            VisualEffect fx = VisualEffect.Create(Effect);
            if (fx == null) return null;
            try
            {
                fx.SetFloatParams((int)VisualEffect.tFloatParamType.kParamParticleSizeScale, 0.35f);
                fx.SetFloatParams((int)VisualEffect.tFloatParamType.kParamEmitRateScale, 0.18f);
                fx.SetFloatParams((int)VisualEffect.tFloatParamType.kParamParticleLifeScale, 0.65f);
                return fx;
            }
            catch { fx.Dispose(); throw; }
        }

        private static void Add(ulong id, GameObject obj)
        {
            EdgeEffects pair = new EdgeEffects();
            bool kept = false;
            try
            {
                pair.Top = Create(); pair.Bottom = Create();
                if (pair.Top == null || pair.Bottom == null) return;
                Position(pair, obj);
                if (!pair.Top.Start() || !pair.Bottom.Start()) return;
                effects.Add(id, pair); kept = true;
            }
            finally { if (!kept) Dispose(pair); }
        }

        private static void Stop(VisualEffect fx)
        {
            if (fx == null) return;
            try { fx.Stop(); } finally { fx.Dispose(); }
        }
        private static void Dispose(EdgeEffects pair)
        {
            try { Stop(pair.Top); } finally { Stop(pair.Bottom); }
        }
        private static void Remove(ulong id)
        {
            EdgeEffects pair = effects[id]; effects.Remove(id);
            Dispose(pair);
        }
        internal static void Clear()
        {
            lotId = 0UL; offset = 0; nextRotation = 0L;
            if (effects.Count == 0) return;
            ResetException reset = null;
            foreach (ulong id in new List<ulong>(effects.Keys))
            {
                try { Remove(id); }
                catch (ResetException error) { reset = error; }
                catch (Exception error) { JournalBootstrap.ReportOnce("Enchanted sparkle cleanup", error); }
            }
            if (reset != null) throw reset;
        }
    }
}
