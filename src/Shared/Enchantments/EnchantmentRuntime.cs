namespace Arcana
{
    using global::System;
    using global::System.Collections.Generic;
    using global::System.Globalization;
    using global::Sims3.Gameplay;
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.EventSystem;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;

    internal enum EnchantmentState
    {
        Active,
        Inactive,
        Suppressed,
        Away
    }

    internal static class EnchantmentRuntime
    {
        internal const int RefreshBeats = 3;
        private const int SearchBackoff = 4;

        private static readonly List<EnchantmentRecord> linkCharms = new List<EnchantmentRecord>();
        private static readonly Dictionary<ulong, List<EnchantmentRecord>> byObject = new Dictionary<ulong, List<EnchantmentRecord>>();

        private static readonly Dictionary<ulong, bool> boundObjects = new Dictionary<ulong, bool>();
        private static readonly Dictionary<ulong, bool> unknownObjects = new Dictionary<ulong, bool>();
        private static readonly Dictionary<ulong, GameObject> resolved = new Dictionary<ulong, GameObject>();
        private static readonly Dictionary<ulong, Dictionary<string, List<EnchantmentRecord>>> carried = new Dictionary<ulong, Dictionary<string, List<EnchantmentRecord>>>();
        private static readonly Dictionary<ulong, List<EnchantmentRecord>> placed = new Dictionary<ulong, List<EnchantmentRecord>>();
        internal static readonly Dictionary<ulong, List<EnchantmentRecord>> VisitorLots = new Dictionary<ulong, List<EnchantmentRecord>>();
        private static readonly Dictionary<ulong, ulong> holders = new Dictionary<ulong, ulong>();
        private static readonly Dictionary<ulong, bool> lastPlaced = new Dictionary<ulong, bool>();
        private static readonly Dictionary<ulong, int> searchWait = new Dictionary<ulong, int>();
        private static readonly Dictionary<ulong, bool> baneLots = new Dictionary<ulong, bool>();
        private static readonly Dictionary<ulong, List<string>> snapshots = new Dictionary<ulong, List<string>>();
        private static bool indexed;
        private static long nextDue = long.MaxValue;
        private static int beat;
        private static bool contextRefreshPending;
        private static int contextRefreshVersion;
        private static AlarmHandle contextWatch = AlarmHandle.kInvalidHandle;
        private static bool contextWatching;
        private static int nextContextPoll;

        internal static bool HasContext { get { return carried.Count > 0 || placed.Count > 0; } }

        internal static Dictionary<ulong, List<EnchantmentRecord>> Placed { get { return placed; } }

        internal static void Invalidate() { indexed = false; }

        internal static void Clear()
        {
            StopContextWatch();
            EnchantmentSparkles.Clear();
            linkCharms.Clear();
            byObject.Clear();
            boundObjects.Clear();
            unknownObjects.Clear();
            resolved.Clear();
            carried.Clear();
            placed.Clear();
            VisitorLots.Clear();
            holders.Clear();
            lastPlaced.Clear();
            searchWait.Clear();
            baneLots.Clear();
            snapshots.Clear();
            indexed = false;
            nextDue = long.MaxValue;
            beat = 0;
            contextRefreshPending = false;
            contextRefreshVersion++;
            EnchantmentEffects.Clear();
        }

        private static void Index()
        {
            if (indexed) return;
            linkCharms.Clear();
            byObject.Clear();
            boundObjects.Clear();
            unknownObjects.Clear();
            nextDue = long.MaxValue;
            List<EnchantmentRecord> records = FairyEnchantments.Records;
            for (int i = records.Count - 1; i >= 0; i--)
            {
                EnchantmentRecord record = records[i];
                if (record == null || record.Id == 0UL) { records.RemoveAt(i); continue; }
                if (record.ObjectId != 0UL) boundObjects[record.ObjectId] = true;
                if (!record.KnownRecipe)
                {
                    if (record.ObjectId != 0UL) unknownObjects[record.ObjectId] = true;
                    continue;
                }
                if (record.Recipe == EnchantmentTuning.BetterTogether) linkCharms.Add(record);
                if (record.Timed && record.Expires < nextDue) nextDue = record.Expires;
                if (record.ObjectId == 0UL) continue;
                List<EnchantmentRecord> list;
                if (!byObject.TryGetValue(record.ObjectId, out list)) byObject[record.ObjectId] = list = new List<EnchantmentRecord>();
                list.Add(record);
            }

            foreach (ulong id in new List<ulong>(resolved.Keys))
                if (!boundObjects.ContainsKey(id)) resolved.Remove(id);
            indexed = true;
        }

        internal static bool IsLive(EnchantmentRecord record)
        {
            if (record == null) return false;
            Index();
            List<EnchantmentRecord> list;
            return byObject.TryGetValue(record.ObjectId, out list) && list.Contains(record)
                && (!record.Timed || record.Expires > SimClock.CurrentTicks);
        }

        internal static GameObject Resolve(EnchantmentRecord record)
        {
            if (record == null || record.ObjectId == 0UL) return null;
            GameObject obj;

            if (resolved.TryGetValue(record.ObjectId, out obj) && obj != null && !obj.HasBeenDestroyed) return obj;
            obj = GlobalFunctions.ConvertGuidToObject<GameObject>(new ObjectGuid(record.ObjectId));
            if (obj == null || obj.HasBeenDestroyed) return null;
            resolved[record.ObjectId] = obj;
            return obj;
        }

        internal static List<EnchantmentRecord> On(GameObject obj)
        {
            Index();
            List<EnchantmentRecord> list;
            if (obj == null || !byObject.TryGetValue(obj.ObjectId.Value, out list)) return new List<EnchantmentRecord>();
            return new List<EnchantmentRecord>(list);
        }

        internal static bool IsEnchanted(GameObject obj)
        {
            return obj != null && IsEnchanted(obj.ObjectId.Value);
        }

        internal static bool IsEnchanted(ulong objectId)
        {
            Index();
            return objectId != 0UL && byObject.ContainsKey(objectId);
        }

        internal static bool IsBound(GameObject obj)
        {
            Index();
            return obj != null && boundObjects.ContainsKey(obj.ObjectId.Value);
        }

        internal static bool HasUnknown(GameObject obj)
        {
            Index();
            return obj != null && unknownObjects.ContainsKey(obj.ObjectId.Value);
        }

        internal static EnchantmentRecord Carried(Sim sim, string recipe)
        {
            Dictionary<string, List<EnchantmentRecord>> effects;
            if (sim == null || sim.SimDescription == null || !carried.TryGetValue(sim.SimDescription.SimDescriptionId, out effects)) return null;
            List<EnchantmentRecord> records;
            if (!effects.TryGetValue(recipe, out records) || MagicSuppression.OnLot(sim.LotCurrent)) return null;

            foreach (EnchantmentRecord record in records)
                if (IsLive(record) && Holds(sim, Resolve(record))) return record;
            return null;
        }

        // Checks live inventory ownership directly, so a stale carried index cannot grant or deny a rescue.
        internal static EnchantmentRecord CarriedNow(Sim sim, string recipe)
        {
            if (sim == null || sim.HasBeenDestroyed || sim.SimDescription == null || sim.Inventory == null || MagicSuppression.OnLot(sim.LotCurrent)) return null;
            EnchantmentRecord chosen = null;
            foreach (EnchantmentRecord record in FairyEnchantments.Records)
                if (record != null && record.Recipe == recipe && record.Uses != 0 && IsLive(record) && Holds(sim, Resolve(record))
                    && (chosen == null || record.Id < chosen.Id)) chosen = record;
            return chosen;
        }

        internal static bool Spend(ulong id, out int left)
        {
            left = 0;
            EnchantmentRecord record = null;
            foreach (EnchantmentRecord candidate in FairyEnchantments.Records)
                if (candidate != null && candidate.Id == id) { record = candidate; break; }
            if (record == null) return false;
            if (record.Uses > 0) record.Uses--;
            left = Math.Max(0, record.Uses);
            if (ArcanaEvents.On) ArcanaEvents.Write("enchant", "record.consumed", (long)record.Id, "recipe", record.Recipe, "uses", record.Uses);
            if (record.Uses == 0) End(record, true);
            else Invalidate();
            return true;
        }

        internal static bool HasBane { get { return baneLots.Count != 0; } }
        internal static bool HasLinkCharms { get { Index(); return linkCharms.Count != 0; } }

        internal static Dictionary<ulong, EnchantmentRecord> LinkCarriers(Sim[] sims)
        {
            Dictionary<ulong, EnchantmentRecord> result = new Dictionary<ulong, EnchantmentRecord>();
            if (!HasLinkCharms) return result;
            HolderEvaluation evaluation = new HolderEvaluation();
            foreach (EnchantmentRecord record in linkCharms)
            {
                if (!IsLive(record)) { ArcanaEvents.Charm(record, null, "not_live"); continue; }
                GameObject obj = Resolve(record);
                if (obj == null || !obj.InInventory)
                {
                    ArcanaEvents.Charm(record, null, obj == null ? "unresolved" : "not_in_inventory");
                    continue;
                }
                Sim sim = LiveKnownHolder(record, obj, evaluation);
                // A transferred item may have an unset or stale inventory parent before the context refresh.
                if (!Holds(sim, obj))
                {
                    if (sims == null) sims = Sims3.Gameplay.Queries.GetObjects<Sim>();
                    foreach (Sim candidate in sims)
                    {
                        if (!Holds(candidate, obj)) continue;
                        if (sim != null && sim != candidate) { sim = null; break; }
                        sim = candidate;
                    }
                }
                if (!Holds(sim, obj)) { ArcanaEvents.Charm(record, null, "owner_unresolved"); continue; }
                if (MagicSuppression.OnLot(sim.LotCurrent)) { ArcanaEvents.Charm(record, sim, "suppressed"); continue; }
                ArcanaEvents.Charm(record, sim, "held");
                ulong id = sim.SimDescription.SimDescriptionId;
                EnchantmentRecord prior;
                if (!result.TryGetValue(id, out prior) || record.Id < prior.Id) result[id] = record;
            }
            return result;
        }

        internal static bool HoldsHomeward(Sim sim, GameObject obj)
        {
            if (sim == null || sim.HasBeenDestroyed || sim.SimDescription == null || sim.Inventory == null) return false;
            if (obj != null)
            {
                if (!Holds(sim, obj)) return false;
                foreach (EnchantmentRecord record in On(obj))
                    if (record.Recipe == "inventory_homeward" && IsLive(record)) return true;
                return false;
            }
            // Verify live inventory ownership even before the context cache has refreshed.
            foreach (EnchantmentRecord record in FairyEnchantments.Records)
                if (record.Recipe == "inventory_homeward" && IsLive(record) && Holds(sim, Resolve(record))) return true;
            return false;
        }

        internal static List<EnchantmentRecord> PlacedOn(Lot lot)
        {
            List<EnchantmentRecord> list;
            return lot != null && placed.TryGetValue(lot.LotId, out list) ? list : null;
        }

        internal static bool BaneOn(Lot lot)
        {
            if (lot == null || !baneLots.ContainsKey(lot.LotId)) return false;
            List<EnchantmentRecord> records;
            if (!placed.TryGetValue(lot.LotId, out records)) return false;
            foreach (EnchantmentRecord record in records)
            {
                if (record.Recipe != MagicSuppression.Bane || !IsLive(record)) continue;
                GameObject obj = Resolve(record);
                if (IsPlaced(obj) && obj.LotCurrent == lot) return true;
            }
            return false;
        }

        internal static IEnumerable<ulong> Carriers { get { return carried.Keys; } }

        internal static bool IsPlaced(GameObject obj)
        {
            return obj != null && obj.InWorld && !obj.InInventory && obj.LotCurrent != null;
        }

        private static Sim HolderOf(EnchantmentRecord record, HolderEvaluation evaluation)
        {
            ulong id;
            return holders.TryGetValue(record.Id, out id) ? evaluation.SimFor(id) : null;
        }

        internal static EnchantmentState StateOf(EnchantmentRecord record)
        {
            GameObject obj = Resolve(record);
            if (obj == null) return EnchantmentState.Away;
            EnchantmentRecipe recipe = EnchantmentCatalog.Find(record.Recipe);
            if (recipe == null) return EnchantmentState.Inactive;
            if (recipe.Household)
            {
                if (!IsPlaced(obj)) return EnchantmentState.Inactive;
                return recipe.Id != MagicSuppression.Bane && BaneOn(obj.LotCurrent) ? EnchantmentState.Suppressed : EnchantmentState.Active;
            }
            Sim holder = LiveKnownHolder(record, obj);
            if (holder == null) return EnchantmentState.Inactive;
            return BaneOn(holder.LotCurrent) ? EnchantmentState.Suppressed : EnchantmentState.Active;
        }

        internal static void Tick(Sim[] sims)
        {
            Index();
            bool any = FairyEnchantments.Records.Count > 0 || carried.Count > 0 || placed.Count > 0;
            if (any && SimClock.CurrentTicks >= nextDue && ExpireDue(SimClock.CurrentTicks))
            {
                beat = 0;
                RefreshAll(sims);
                return;
            }
            if (++beat < RefreshBeats)
            {
                EnchantmentSparkles.Pulse();
                SupernaturalVisitors.Pulse(false);
                EnchantmentEffects.PulseClownMood();
                if (HasBane || HasLinkCharms) EnchantmentEffects.ReconcileLinkAndBane(sims);
                return;
            }
            beat = 0;
            if (any)
            {
                Refresh(sims);
                UpdateContextAlarm();
                EnchantmentEffects.Pulse(sims);
            }
            EnchantmentSparkles.Pulse();
            SupernaturalVisitors.Pulse(true);
            EnchantmentEffects.PulseClownMood();
            InstallForTinkers(sims);
        }

        internal static void RefreshNow() { RefreshAll(Sims3.Gameplay.Queries.GetObjects<Sim>()); }

        internal static void RefreshAll(Sim[] sims)
        {
            contextRefreshVersion++;
            contextRefreshPending = false;
            Invalidate();
            Refresh(sims);
            UpdateContextAlarm();
            EnchantmentSparkles.Pulse();
            EnchantmentEffects.Pulse(sims);
            SupernaturalVisitors.Pulse(false);
            EnchantmentEffects.PulseClownMood();
            JournalBootstrap.RefreshMeter();
        }

        private static bool ExpireDue(long now)
        {
            bool ended = false;
            List<EnchantmentRecord> due = new List<EnchantmentRecord>();
            foreach (EnchantmentRecord record in FairyEnchantments.Records)
                if (record.KnownRecipe && record.Timed && record.Expires <= now) due.Add(record);
            foreach (EnchantmentRecord record in due)
                if (!Promote(record)) { End(record, false); ended = true; }
            Invalidate();
            Index();
            return ended;
        }

        private static bool Promote(EnchantmentRecord record)
        {
            if (!record.KnownRecipe || record.Permanent) return false;
            PerkRecord perks = FairyProgressStore.Ledger.ReadCommitted(record.Creator);
            long wanted = TinkerPerks.Owns(perks, TinkerPerks.Heirlooms) ? EnchantmentCatalog.Permanent
                : TinkerPerks.Owns(perks, TinkerPerks.MadeToLast) && record.Timed ? EnchantmentCatalog.Lifetime : 0L;
            if (wanted == 0L || wanted == record.Expires) return false;
            record.Expires = wanted;
            SimDescription creator = SimDescription.Find(record.Creator);
            if (creator != null) FairyEnchantments.UpdateSlot(creator, record);
            Invalidate();
            return true;
        }

        internal static void End(EnchantmentRecord record, bool refresh)
        {
            if (record == null || !FairyEnchantments.Records.Remove(record)) return;
            if (ArcanaEvents.On) ArcanaEvents.Write("enchant", "record.ended", (long)record.Id, "recipe", record.Recipe, "creator", record.Creator.ToString("x"));
            EnchantmentEffects.Released(record);
            SimDescription creator = SimDescription.Find(record.Creator);
            if (creator != null) FairyEnchantments.RemoveSlot(creator, record.Id);
            FairyEnchantments.RememberEnded(record.Id);
            holders.Remove(record.Id);
            lastPlaced.Remove(record.Id);
            searchWait.Remove(record.Id);
            Invalidate();
            if (refresh) RefreshNow();
        }

        // Prepare the record before changing slots or power.
        internal static EnchantmentRecord CommitCast(Sim creator, GameObject target, EnchantmentRecipe recipe, int emotion,
            PerkRecord perks, CastingRules rules, CostQuote quote, EnchantmentRecord replaced, ulong release,
            List<EnchantmentRecord> worldRecords, out List<EnchantmentRecord> ended)
        {
            ended = new List<EnchantmentRecord>();
            if (!object.ReferenceEquals(worldRecords, FairyEnchantments.sRecords) || rules.Suppressed || MagicSuppression.Blocks(creator, target)) return null;
            if ((quote.Kind == ChargeKind.Free) != ArcanaCheats.FreeEnchanting) return null;
            SpellKnowledgeSkill state = FairyPower.Read(creator.SimDescription, false);
            if (state == null) return null;
            float power = FairyPower.Get(creator, rules);
            if (!quote.FullReserve) SharedPower.TracePayment(creator, "enchant", quote.Upfront, power);
            float shortfall = 0f;
            if (quote.FullReserve || SharedPower.Partner(creator) == null)
            {
                if (!quote.Affordable(power, rules.Capacity)) return null;
            }
            else if (!SharedPower.Split(creator, quote.Upfront, power, out shortfall)) return null;
            ulong owner = creator.SimDescription.SimDescriptionId;
            if (replaced != null && (!worldRecords.Contains(replaced) || replaced.Creator != owner || replaced.ObjectId != target.ObjectId.Value || !replaced.KnownRecipe)) return null;
            if (release != 0UL && !EnchantmentMenu.Holds(creator, release)) return null;

            List<EnchantmentRecord> remaining = new List<EnchantmentRecord>();
            foreach (EnchantmentRecord old in worldRecords)
            {
                if ((old == replaced && replaced != null) || (release != 0UL && old != null && old.KnownRecipe && old.Creator == owner && old.Group == release)) ended.Add(old);
                else remaining.Add(old);
            }
            EnchantmentRecord record = new EnchantmentRecord();
            record.Id = FairyEnchantments.NewId();
            record.Group = record.Id;
            record.Recipe = recipe.Id;
            record.Creator = owner;
            record.ObjectId = target.ObjectId.Value;

            for (int i = remaining.Count - 1; i >= 0; i--)
            {
                EnchantmentRecord existing = remaining[i];
                if (existing != null && existing.KnownRecipe && existing.ObjectId == record.ObjectId) { record.Group = existing.Group; break; }
            }
            record.Expires = EnchantmentCatalog.Expiry(recipe, perks, SimClock.CurrentTicks);
            record.Uses = recipe.Uses;
            record.Emotion = emotion < 0 ? -1 : 1;
            record.Holder = target.InInventory ? owner : 0UL;
            record.Shape = ShapeOf(target);
            remaining.Add(record);

            List<string> slots = state.EnchantmentSlots;
            List<string> released = state.EnchantmentReleased;
            List<ulong> endedIds = FairyEnchantments.Ended;
            List<string> nextSlots = new List<string>();
            List<string> nextReleased = new List<string>(released);
            List<ulong> nextEnded = new List<ulong>(endedIds);
            foreach (EnchantmentRecord old in ended)
            {
                if (!nextEnded.Contains(old.Id)) nextEnded.Add(old.Id);
                if (nextEnded.Count > FairyEnchantments.EndedMemory) nextEnded.RemoveRange(0, nextEnded.Count - FairyEnchantments.EndedMemory);
            }
            foreach (string text in slots)
            {
                EnchantmentSlot slot;
                if (!EnchantmentSlot.TryDecode(text, out slot)) { nextSlots.Add(text); continue; }
                bool localEnd = false;
                foreach (EnchantmentRecord old in ended) if (old.Id == slot.Id) { localEnd = true; break; }
                if (localEnd) continue;
                if (release != 0UL && slot.Group == release && slot.KnownRecipe)
                {
                    string id = EnchantmentRecord.Hex(slot.Id);
                    if (!nextReleased.Contains(id)) nextReleased.Add(id);
                    if (nextReleased.Count > FairyEnchantments.EndedMemory) nextReleased.RemoveAt(0);
                    continue;
                }
                nextSlots.Add(text);
            }
            EnchantmentSlot added = new EnchantmentSlot();
            added.Id = record.Id; added.Group = record.Group; added.Recipe = record.Recipe; added.Expires = record.Expires;
            nextSlots.Add(added.Encode());
            long previousExhaustion = state.FairyExhaustEnds;
            long exhaustion = quote.FullReserve ? SimClock.CurrentTicks + SimClock.ConvertToTicks(CastingRules.ExhaustionDays * 24f, TimeUnit.Hours) : previousExhaustion;

            float nextPower = power - Math.Min(Math.Max(0f, quote.Upfront - shortfall), Math.Max(0f, power));
            SharedPower.Snapshot partnerUndo = null;
            if (!object.ReferenceEquals(worldRecords, FairyEnchantments.sRecords)) return null;
            List<EnchantmentRecord> oldRecords = new List<EnchantmentRecord>(worldRecords);
            List<string> oldSlots = new List<string>(slots), oldReleased = new List<string>(released);
            List<ulong> oldEnded = new List<ulong>(endedIds);
            if (worldRecords.Capacity < remaining.Count) worldRecords.Capacity = remaining.Count;
            if (slots.Capacity < nextSlots.Count) slots.Capacity = nextSlots.Count;
            if (released.Capacity < nextReleased.Count) released.Capacity = nextReleased.Count;
            if (endedIds.Capacity < nextEnded.Count) endedIds.Capacity = nextEnded.Count;
            try
            {
                if (shortfall > 0.005f && !SharedPower.Draw(creator, shortfall, out partnerUndo))
                    throw new InvalidOperationException("The Better Together partner could not cover the shared cost.");
                ReplaceContents(worldRecords, remaining);
                ReplaceContents(slots, nextSlots);
                ReplaceContents(released, nextReleased);
                ReplaceContents(endedIds, nextEnded);
                state.FairyPower = nextPower;
                state.FairyExhaustEnds = exhaustion;
            }
            catch
            {
                if (partnerUndo != null) SharedPower.Restore(partnerUndo);

                ReplaceContents(worldRecords, oldRecords);
                ReplaceContents(slots, oldSlots);
                ReplaceContents(released, oldReleased);
                ReplaceContents(endedIds, oldEnded);
                state.FairyPower = power;
                state.FairyExhaustEnds = previousExhaustion;
                throw;
            }
            finally { Invalidate(); }
            if (ArcanaEvents.On)
                ArcanaEvents.Write("enchant", "record.committed", (long)record.Id, "recipe", record.Recipe, "creator", ArcanaEvents.Who(creator),
                    "target", ArcanaEvents.What(target), "cost", quote.Upfront, "shared", shortfall, "ended", ended.Count);
            foreach (EnchantmentRecord old in ended)
            {
                holders.Remove(old.Id);
                lastPlaced.Remove(old.Id);
                searchWait.Remove(old.Id);
            }
            return record;
        }

        private static void ReplaceContents<T>(List<T> target, List<T> source)
        {
            target.Clear();
            target.AddRange(source);
        }

        internal static void FinishCast(EnchantmentRecord record, GameObject target, List<EnchantmentRecord> ended, bool refresh)
        {
            foreach (EnchantmentRecord old in ended) EnchantmentEffects.Released(old);
            Invalidate();
            if (target != null && !target.HasBeenDestroyed)
            {
                resolved[record.ObjectId] = target;
                lastPlaced[record.Id] = IsPlaced(target);
                if (record.Holder != 0UL) holders[record.Id] = record.Holder;
                RemoveEnchantment.Install(target);
                if (record.Recipe == "inventory_homeward") EnchantedHomewardObject.Install(target);
            }
            if (refresh) RefreshNow();
        }

        internal static string ShapeOf(GameObject obj)
        {
            string shape = (obj.GetType().Name + "/" + (obj.CatalogName ?? string.Empty)).Replace("|", "/");
            return shape.Length > 80 ? shape.Substring(0, 80) : shape;
        }

        private sealed class HolderEvaluation
        {
            private readonly Dictionary<ulong, Sim> sims = new Dictionary<ulong, Sim>();
            private readonly Dictionary<GameObject, Sim> found = new Dictionary<GameObject, Sim>();
            private readonly Dictionary<GameObject, bool> searched = new Dictionary<GameObject, bool>();

            internal Sim SimFor(ulong id)
            {
                if (id == 0UL) return null;
                Sim sim;
                if (sims.TryGetValue(id, out sim)) return sim;
                SimDescription description = SimDescription.Find(id);
                sim = description == null ? null : description.CreatedSim;
                sims[id] = sim;
                return sim;
            }

            internal Sim Direct(GameObject obj)
            {
                if (obj == null || !obj.InInventory) return null;
                Sim sim;
                if (found.TryGetValue(obj, out sim) && Holds(sim, obj)) return sim;
                global::Sims3.Gameplay.Inventory parent = obj.ItemComp == null ? null : obj.ItemComp.InventoryParent;
                return Remember(obj, parent == null ? null : parent.Owner as Sim);
            }

            internal Sim Remember(GameObject obj, Sim sim)
            {
                if (!Holds(sim, obj)) return null;
                found[obj] = sim;
                return sim;
            }

            internal bool Searched(GameObject obj) { return searched.ContainsKey(obj); }
            internal void MarkSearched(GameObject obj) { searched[obj] = true; }
        }

        private static bool Holds(Sim sim, GameObject obj)
        {
            return obj != null && !obj.HasBeenDestroyed && obj.InInventory && sim != null && !sim.HasBeenDestroyed && sim.SimDescription != null && sim.Inventory != null && sim.Inventory.Contains(obj);
        }

        private static Sim LiveKnownHolder(EnchantmentRecord record, GameObject obj)
        {
            return LiveKnownHolder(record, obj, new HolderEvaluation());
        }

        private static Sim LiveKnownHolder(EnchantmentRecord record, GameObject obj, HolderEvaluation evaluation)
        {
            if (obj == null || !obj.InInventory) return null;

            return evaluation.Direct(obj) ?? evaluation.Remember(obj, HolderOf(record, evaluation))
                ?? evaluation.Remember(obj, Sim.ActiveActor) ?? evaluation.Remember(obj, evaluation.SimFor(record.Holder))
                ?? evaluation.Remember(obj, evaluation.SimFor(record.Creator));
        }

        internal static bool PersonallyCarried(EnchantmentRecord record, GameObject obj)
        {
            return LiveKnownHolder(record, obj) != null;
        }

        internal static void StartContextWatch()
        {
            StopContextWatch();
            contextWatching = true;
            nextContextPoll = System.Environment.TickCount;
            UpdateContextAlarm();
        }

        private static void UpdateContextAlarm()
        {
            if (!contextWatching) return;
            if (FairyEnchantments.Records.Count == 0)
            {
                if (contextWatch == AlarmHandle.kInvalidHandle) return;
                MagicLifecycle.RemoveAlarm(ref contextWatch);
                EnchantmentHoverTips.Stop();
                return;
            }
            if (contextWatch != AlarmHandle.kInvalidHandle) return;
            JournalBootstrap.TryRun("Starting enchantment hover text", EnchantmentHoverTips.Start);
            contextWatch = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, PollContext,
                1f, TimeUnit.Minutes, "Arcana enchantment context", AlarmType.NeverPersisted, null);
        }

        private static void StopContextWatch()
        {
            contextWatching = false;
            EnchantmentHoverTips.Stop();
            MagicLifecycle.RemoveAlarm(ref contextWatch);
        }

        internal static void CheckPlacement(GameObject obj)
        {
            if (!contextWatching || contextRefreshPending || contextWatch == AlarmHandle.kInvalidHandle) return;
            if (IsEnchanted(obj)) QueueContextRefresh();
        }

        // EA Inventory.SetLotOwner sends the receiving Sim and added GameObject.
        // Defer until inventory insertion has completed; ignore unbound objects.
        internal static ListenerAction OnInventoryAdded(Event args)
        {
            Sim sim = args.Actor as Sim;
            GameObject obj = args.TargetObject as GameObject;
            if (obj == null || !IsBound(obj)) return ListenerAction.Keep;
            List<EnchantmentRecord> records;
            bool acquired = false;
            if (sim != null && sim.SimDescription != null && sim.SimDescription.IsGhost && sim.InWorld
                && byObject.TryGetValue(obj.ObjectId.Value, out records))
            {
                foreach (EnchantmentRecord record in records)
                    if (record.Recipe == "inventory_looking_lively" && IsLive(record))
                    {
                        if (!lastPlaced.ContainsKey(record.Id) && record.Holder == sim.SimDescription.SimDescriptionId) continue;
                        acquired = true; break;
                    }
            }
            if (acquired)
            {
                JournalBootstrap.RunLater(delegate
                {
                    if (!Holds(sim, obj)) return;
                    EnchantedGhostPresentation.MarkAcquired(sim);
                    QueueContextRefresh();
                });
            }
            else QueueContextRefresh();
            return ListenerAction.Keep;
        }

        private static void QueueContextRefresh()
        {
            if (!contextWatching || contextRefreshPending) return;
            contextRefreshPending = true;
            int queuedVersion = contextRefreshVersion;
            JournalBootstrap.RunLater(delegate
            {
                if (queuedVersion != contextRefreshVersion) return;
                contextRefreshPending = false;
                try { RefreshNow(); }
                catch (ResetException) { throw; }
                catch (Exception error) { JournalBootstrap.ReportOnce("Refreshing moved enchanted objects", error); }
            });
        }

        private static void PollContext()
        {
            if (!contextWatching || contextRefreshPending || unchecked(System.Environment.TickCount - nextContextPoll) < 0) return;
            WatchContextSafely();
            EnchantmentSparkles.Pulse();

            List<ulong> presentation = new List<ulong>();
            foreach (KeyValuePair<ulong, Dictionary<string, List<EnchantmentRecord>>> entry in carried)
                if (entry.Value.ContainsKey("inventory_daywalker") || entry.Value.ContainsKey("inventory_looking_lively") || entry.Value.ContainsKey(EnchantmentTuning.Moonbound) || entry.Value.ContainsKey(EnchantmentTuning.BetterTogether)) presentation.Add(entry.Key);
            EnchantmentEffects.ReconcilePresentationCarriers(presentation);
        }

        private static void WatchContextSafely()
        {
            try { WatchContext(); }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Watching enchanted objects", error); }
        }

        internal static void WatchContext()
        {
            if (!contextWatching) return;
            nextContextPoll = unchecked(System.Environment.TickCount + 1000);
            if (contextRefreshPending || FairyEnchantments.Records.Count == 0) return;
            HolderEvaluation evaluation = new HolderEvaluation();
            foreach (EnchantmentRecord record in FairyEnchantments.Records)
            {
                GameObject obj = Resolve(record);
                if (obj == null) continue;
                bool wasPlaced;
                lastPlaced.TryGetValue(record.Id, out wasPlaced);
                bool isPlaced = IsPlaced(obj);
                Sim previous = HolderOf(record, evaluation);
                Sim current = LiveKnownHolder(record, obj, evaluation);
                bool changed = wasPlaced != isPlaced || previous != current;
                EnchantmentRecipe recipe = EnchantmentCatalog.Find(record.Recipe);
                if (!changed && isPlaced && recipe != null && recipe.Household)
                {
                    List<EnchantmentRecord> list;
                    changed = !placed.TryGetValue(obj.LotCurrent.LotId, out list) || !list.Contains(record);
                }
                if (!changed) continue;
                QueueContextRefresh();
                break;
            }
        }

        private static Sim FindHolder(EnchantmentRecord record, GameObject obj, Sim[] sims, HolderEvaluation evaluation)
        {
            Sim holder = evaluation.Direct(obj) ?? evaluation.Remember(obj, evaluation.SimFor(record.Holder))
                ?? evaluation.Remember(obj, evaluation.SimFor(record.Creator)) ?? evaluation.Remember(obj, Sim.ActiveActor);
            if (holder != null) { searchWait.Remove(record.Id); return holder; }
            int wait;
            if (searchWait.TryGetValue(record.Id, out wait) && wait > 0) { searchWait[record.Id] = wait - 1; return null; }
            if (!evaluation.Searched(obj))
            {
                evaluation.MarkSearched(obj);
                foreach (Sim sim in sims)
                {
                    holder = evaluation.Remember(obj, sim);
                    if (holder != null) { searchWait.Remove(record.Id); return holder; }
                }
            }
            searchWait[record.Id] = SearchBackoff;
            return null;
        }

        // Rebuild object locations without deleting unresolved items; remove only confirmed destroyed
        // objects.
        private static void Refresh(Sim[] sims)
        {
            Index();
            carried.Clear();
            placed.Clear();
            VisitorLots.Clear();
            baneLots.Clear();
            List<EnchantmentRecord> destroyed = new List<EnchantmentRecord>();
            Dictionary<ulong, bool> creators = new Dictionary<ulong, bool>();
            HolderEvaluation evaluation = new HolderEvaluation();
            Dictionary<ulong, List<string>> held = new Dictionary<ulong, List<string>>();
            Dictionary<ulong, bool> gone = new Dictionary<ulong, bool>();
            foreach (KeyValuePair<ulong, GameObject> entry in resolved)
                if (entry.Value != null && entry.Value.HasBeenDestroyed) gone[entry.Key] = true;
            foreach (ulong id in new List<ulong>(resolved.Keys))
                if (resolved[id] == null || gone.ContainsKey(id)) resolved.Remove(id);
            foreach (EnchantmentRecord record in FairyEnchantments.Records)
            {
                creators[record.Creator] = true;
                if (gone.ContainsKey(record.ObjectId))
                {
                    bool wasPlaced;
                    lastPlaced.TryGetValue(record.Id, out wasPlaced);
                    Sim lastHolder = HolderOf(record, evaluation);
                    if (wasPlaced || (lastHolder != null && !lastHolder.HasBeenDestroyed)) destroyed.Add(record);
                    continue;
                }
                GameObject obj = Resolve(record);
                if (obj == null) continue;
                EnchantmentRecipe recipe = EnchantmentCatalog.Find(record.Recipe);
                if (recipe != null) RemoveEnchantment.Install(obj);
                if (record.Recipe == "inventory_homeward") EnchantedHomewardObject.Install(obj);
                if (IsPlaced(obj))
                {
                    lastPlaced[record.Id] = true;
                    holders.Remove(record.Id);
                    searchWait.Remove(record.Id);
                    if (recipe == null || !recipe.Household) continue;
                    List<EnchantmentRecord> list;
                    if (!placed.TryGetValue(obj.LotCurrent.LotId, out list)) placed[obj.LotCurrent.LotId] = list = new List<EnchantmentRecord>();
                    list.Add(record);
                    if (record.Recipe == SupernaturalVisitors.Clown || record.Recipe == SupernaturalVisitors.Spirits)
                        VisitorLots[obj.LotCurrent.LotId] = list;
                    if (record.Recipe == MagicSuppression.Bane) baneLots[obj.LotCurrent.LotId] = true;
                    continue;
                }
                bool previouslyPlaced;
                lastPlaced.TryGetValue(record.Id, out previouslyPlaced);
                Sim previousHolder = HolderOf(record, evaluation);
                lastPlaced[record.Id] = false;
                if (!obj.InInventory) { holders.Remove(record.Id); searchWait.Remove(record.Id); continue; }
                Sim holder = FindHolder(record, obj, sims, evaluation);
                if (holder == null) { holders.Remove(record.Id); continue; }
                if (record.Recipe == "inventory_homeward") EnchantedHomeward.Install(holder);
                if (record.Recipe == "inventory_looking_lively" && (previouslyPlaced || (previousHolder != null && previousHolder != holder)))
                    EnchantedGhostPresentation.MarkAcquired(holder);
                holders[record.Id] = holder.SimDescription.SimDescriptionId;
                record.Holder = holder.SimDescription.SimDescriptionId;
                record.Shape = ShapeOf(obj);
                List<string> snapshot;
                if (!held.TryGetValue(record.Holder, out snapshot)) held[record.Holder] = snapshot = new List<string>();
                snapshot.Add(record.Encode());
                if (recipe == null || recipe.Household) continue;
                Dictionary<string, List<EnchantmentRecord>> effects;
                if (!carried.TryGetValue(record.Holder, out effects)) carried[record.Holder] = effects = new Dictionary<string, List<EnchantmentRecord>>();
                List<EnchantmentRecord> sources;
                if (!effects.TryGetValue(record.Recipe, out sources)) effects[record.Recipe] = sources = new List<EnchantmentRecord>();
                sources.Add(record);
            }
            foreach (EnchantmentRecord record in destroyed) End(record, false);
            Snapshot(held);

            if (creators.Count <= 1)
            {
                foreach (ulong id in creators.Keys) Reconcile(SimDescription.Find(id));
            }
            else
            {
                Dictionary<ulong, List<EnchantmentRecord>> groups = new Dictionary<ulong, List<EnchantmentRecord>>();
                Dictionary<EnchantmentRecord, bool> live = new Dictionary<EnchantmentRecord, bool>();
                foreach (EnchantmentRecord record in FairyEnchantments.Records)
                {
                    List<EnchantmentRecord> group;
                    if (!groups.TryGetValue(record.Creator, out group)) groups[record.Creator] = group = new List<EnchantmentRecord>();
                    group.Add(record);
                    live[record] = true;
                }
                foreach (ulong id in creators.Keys)
                {
                    List<EnchantmentRecord> group;
                    if (!groups.TryGetValue(id, out group)) group = new List<EnchantmentRecord>();
                    Reconcile(SimDescription.Find(id), group, live);
                }
            }
            foreach (EnchantmentRecord record in new List<EnchantmentRecord>(FairyEnchantments.Records)) Promote(record);
            if (destroyed.Count > 0) Invalidate();
        }

        // A carrier's saved copy restores enchantments when travel recreates their inventory items.
        private static void Snapshot(Dictionary<ulong, List<string>> held)
        {
            foreach (ulong id in new List<ulong>(snapshots.Keys))
                if (!held.ContainsKey(id)) { Store(id, new List<string>()); snapshots.Remove(id); }
            foreach (KeyValuePair<ulong, List<string>> entry in held)
            {
                List<string> previous;
                if (snapshots.TryGetValue(entry.Key, out previous) && Same(previous, entry.Value)) continue;
                snapshots[entry.Key] = entry.Value;
                Store(entry.Key, entry.Value);
            }
        }

        private static void Store(ulong holder, List<string> values)
        {
            SimDescription description = SimDescription.Find(holder);
            SpellKnowledgeSkill state = SpellKnowledge.Read(description, values.Count > 0);
            if (state == null) return;
            // Keep unresolved travel records until an end or a matching object is confirmed; identical
            // models are ambiguous.
            List<string> previous = new List<string>(state.EnchantmentCarried);
            Dictionary<ulong, bool> included = new Dictionary<ulong, bool>();
            foreach (string value in values)
            {
                EnchantmentRecord record = EnchantmentRecord.Decode(value);
                if (record != null) included[record.Id] = true;
            }
            state.EnchantmentCarried.Clear();
            state.EnchantmentCarried.AddRange(values);
            foreach (string value in previous)
            {
                EnchantmentRecord pending = EnchantmentRecord.Decode(value);
                if (pending == null || included.ContainsKey(pending.Id) || FairyEnchantments.Ended.Contains(pending.Id)) continue;
                EnchantmentRecord current = FairyEnchantments.Find(pending.Id);
                SimDescription creator = SimDescription.Find(pending.Creator);
                if (pending.KnownRecipe && current == null && creator != null && !HasSlot(creator, pending.Id)) continue;
                if (current != null && !current.SameIdentity(pending))
                {
                    if (!pending.KnownRecipe) state.EnchantmentCarried.Add(value);
                    continue;
                }
                if (Resolve(current) != null || (pending.KnownRecipe && pending.Timed && pending.Expires <= SimClock.CurrentTicks)) continue;
                state.EnchantmentCarried.Add(value);
                included[pending.Id] = true;
            }
        }

        private static bool Same(List<string> first, List<string> second)
        {
            if (first.Count != second.Count) return false;
            for (int i = 0; i < first.Count; i++) if (first[i] != second[i]) return false;
            return true;
        }

        internal static void Reconcile(SimDescription creator)
        {
            Reconcile(creator, null, null);
        }

        private static void Reconcile(SimDescription creator, List<EnchantmentRecord> group, Dictionary<EnchantmentRecord, bool> live)
        {
            if (creator == null) return;
            SpellKnowledgeSkill state = SpellKnowledge.Read(creator, false);
            if (state == null) return;
            ulong id = creator.SimDescriptionId;
            foreach (string text in new List<string>(state.EnchantmentReleased))
            {
                ulong released;
                if (!EnchantmentRecord.TryHex(text, out released)) { state.EnchantmentReleased.Remove(text); continue; }
                EnchantmentRecord record = FairyEnchantments.Find(released);
                if (record == null) continue;
                End(record, false);
                if (live != null) live.Remove(record);
                state.EnchantmentReleased.Remove(text);
            }
            if (creator.IsDead) UpdateHeirlooms(creator, group, live);
            Dictionary<ulong, bool> slotted = new Dictionary<ulong, bool>();
            foreach (EnchantmentSlot slot in FairyEnchantments.Slots(creator))
            {
                if (FairyEnchantments.Ended.Remove(slot.Id) || SlotLapsed(slot, id)) { FairyEnchantments.RemoveSlot(creator, slot.Id); continue; }
                slotted[slot.Id] = true;
            }
            foreach (EnchantmentRecord record in group ?? new List<EnchantmentRecord>(FairyEnchantments.Records))
            {
                if (record.Creator != id || (live != null && !live.ContainsKey(record))) continue;
                bool here = Resolve(record) != null;
                if (here && !slotted.ContainsKey(record.Id)) FairyEnchantments.AddSlot(creator, record);
                else if (record.KnownRecipe && !here && !slotted.ContainsKey(record.Id))
                {
                    End(record, false);
                    if (live != null) live.Remove(record);
                }
            }
        }

        private static bool SlotLapsed(EnchantmentSlot slot, ulong creator)
        {
            if (!slot.KnownRecipe || slot.Expires <= 0L || slot.Expires > SimClock.CurrentTicks || FairyEnchantments.Find(slot.Id) != null) return false;
            PerkRecord perks = FairyProgressStore.Ledger.ReadCommitted(creator);
            return !TinkerPerks.Owns(perks, TinkerPerks.MadeToLast) && !TinkerPerks.Owns(perks, TinkerPerks.Heirlooms);
        }

        private static void UpdateHeirlooms(SimDescription creator, List<EnchantmentRecord> group, Dictionary<EnchantmentRecord, bool> live)
        {
            bool changed = false;
            bool heirlooms = TinkerPerks.Owns(FairyProgressStore.Ledger.ReadCommitted(creator), TinkerPerks.Heirlooms);
            foreach (EnchantmentRecord record in group ?? new List<EnchantmentRecord>(FairyEnchantments.Records))
            {
                if ((live != null && !live.ContainsKey(record)) || !record.KnownRecipe || record.Creator != creator.SimDescriptionId || record.Permanent) continue;
                if (heirlooms)
                {
                    record.Expires = EnchantmentCatalog.Permanent;
                    changed = true;
                }
                else if (record.Lifetime)
                {
                    End(record, false);
                    changed = true;
                    if (live != null) live.Remove(record);
                }
            }
            if (changed) Invalidate();
        }

        private static void InstallForTinkers(Sim[] sims)
        {
            foreach (Sim sim in sims)
            {
                if (sim == null || sim.HasBeenDestroyed || sim.Inventory == null || !FairyPower.IsFairy(sim)) continue;
                if (EnchantmentCatalog.UnlockedTier(FairyProgressStore.Ledger.ReadCommitted(sim.SimDescription)) < 0) continue;
                foreach (GameObject item in sim.Inventory.FindAll<GameObject>(false)) EnchantObject.Install(item);
            }
        }

        internal static List<string> ExportCarried(SimDescription owner, List<string> current)
        {
            try
            {
                Sim sim = owner == null ? null : owner.CreatedSim;
                if (sim == null || sim.HasBeenDestroyed || sim.Inventory == null) return current ?? new List<string>();
                Index();
                List<string> result = new List<string>();
                Dictionary<ulong, bool> listed = new Dictionary<ulong, bool>();
                foreach (EnchantmentRecord record in FairyEnchantments.Records)
                {
                    GameObject obj = Resolve(record);
                    if (obj == null || !sim.Inventory.Contains(obj)) continue;
                    record.Shape = ShapeOf(obj);
                    result.Add(record.Encode());
                    listed[record.Id] = true;
                }

                foreach (string text in current ?? new List<string>())
                {
                    EnchantmentRecord earlier = EnchantmentRecord.Decode(text);
                    if (earlier == null || listed.ContainsKey(earlier.Id) || FairyEnchantments.Ended.Contains(earlier.Id)) continue;
                    EnchantmentRecord existing = FairyEnchantments.Find(earlier.Id);
                    if (Resolve(existing) == null || (!earlier.KnownRecipe && !existing.SameIdentity(earlier))) result.Add(text);
                }
                return result;
            }
            catch (ResetException)
            {
                throw;
            }
            catch (Exception error)
            {
                JournalBootstrap.Report("Packing enchanted items for travel", error);
                return current ?? new List<string>();
            }
        }

        internal static void Adopt(Sim sim)
        {
            if (sim == null || sim.HasBeenDestroyed || sim.SimDescription == null || sim.Inventory == null) return;
            if (!AdoptRecords(sim)) return;
            Reconcile(sim.SimDescription);
            RefreshNow();
        }

        internal static void AdoptPresentation(Sim sim)
        {
            if (sim == null || sim.HasBeenDestroyed || sim.SimDescription == null || sim.Inventory == null || !sim.InWorld
                || sim.SimDescription.CreatedSim != sim) return;
            bool ghost = sim.SimDescription.IsGhost, vampire = sim.SimDescription.IsVampire;
            if ((ghost || vampire) && !MagicSuppression.OnLot(sim.LotCurrent))
            {
                bool missingGhost = ghost && Carried(sim, "inventory_looking_lively") == null;
                bool missingSun = vampire && Carried(sim, "inventory_daywalker") == null;
                bool refresh = false;
                Index();
                if (missingGhost || missingSun)
                    foreach (EnchantmentRecord record in FairyEnchantments.Records)
                    {
                        if (record == null || !((missingGhost && record.Recipe == "inventory_looking_lively")
                            || (missingSun && record.Recipe == "inventory_daywalker"))) continue;
                        if (!IsLive(record) || !Holds(sim, Resolve(record))) continue;
                        searchWait.Remove(record.Id);
                        refresh = true;
                    }
                if (refresh) RefreshNow();
            }

            EnchantedGhostPresentation.Reconcile(sim);
        }

        internal static void AdoptAll(Sim[] sims)
        {
            List<SimDescription> arrivals = new List<SimDescription>();
            foreach (Sim sim in sims)
                if (sim != null && !sim.HasBeenDestroyed && sim.SimDescription != null && sim.Inventory != null && AdoptRecords(sim))
                    arrivals.Add(sim.SimDescription);
            foreach (SimDescription arrival in arrivals) Reconcile(arrival);
        }

        private static bool AdoptRecords(Sim sim)
        {
            SpellKnowledgeSkill state = SpellKnowledge.Read(sim.SimDescription, false);
            if (state == null || (state.EnchantmentCarried.Count == 0 && state.EnchantmentSlots.Count == 0 && state.EnchantmentReleased.Count == 0)) return false;
            if (state.EnchantmentCarried.Count > 0)
            {
                List<string> pending = new List<string>(state.EnchantmentCarried);
                Index();
                List<GameObject> items = sim.Inventory.FindAll<GameObject>(false);
                Dictionary<ulong, GameObject> groups = new Dictionary<ulong, GameObject>();

                foreach (string text in pending)
                {
                    EnchantmentRecord incoming = EnchantmentRecord.Decode(text);
                    if (incoming == null || FairyEnchantments.Ended.Contains(incoming.Id)) continue;
                    EnchantmentRecord existing = FairyEnchantments.Find(incoming.Id);
                    if (existing == null || !existing.SameIdentity(incoming)) continue;
                    GameObject obj = Resolve(existing);
                    if (obj == null || !sim.Inventory.Contains(obj)) continue;
                    GameObject previous;
                    if (!groups.TryGetValue(incoming.Group, out previous)) groups[incoming.Group] = obj;
                    else if (!object.ReferenceEquals(previous, obj)) groups[incoming.Group] = null;
                }
                foreach (string text in pending)
                {
                    EnchantmentRecord incoming = EnchantmentRecord.Decode(text);
                    if (incoming == null || FairyEnchantments.Ended.Contains(incoming.Id)) continue;
                    EnchantmentRecord existing = FairyEnchantments.Find(incoming.Id);
                    if (existing != null && !existing.SameIdentity(incoming)) continue;
                    if (Resolve(existing) != null) continue;
                    SimDescription maker = SimDescription.Find(incoming.Creator);
                    if (existing == null && maker != null && !HasSlot(maker, incoming.Id)) continue;
                    GameObject match;
                    if (!groups.TryGetValue(incoming.Group, out match))
                    {
                        match = null;
                        foreach (GameObject item in items)
                            if (item != null && !item.HasBeenDestroyed && !boundObjects.ContainsKey(item.ObjectId.Value) && !groups.ContainsValue(item)
                                && ShapeOf(item) == incoming.Shape)
                            {
                                if (match != null) { match = null; break; }
                                match = item;
                            }
                        groups[incoming.Group] = match;
                    }
                    if (match == null || ShapeOf(match) != incoming.Shape) continue;
                    EnchantmentRecord target = existing ?? incoming;
                    target.ObjectId = match.ObjectId.Value;
                    target.Holder = sim.SimDescription.SimDescriptionId;
                    target.Expires = incoming.Expires;
                    target.Uses = incoming.Uses;
                    if (existing == null) FairyEnchantments.Records.Add(incoming);
                    resolved[target.ObjectId] = match;
                    if (target.KnownRecipe)
                    {
                        EnchantObject.Install(match);
                        RemoveEnchantment.Install(match);
                    }
                    Invalidate();
                    Index();
                }
            }
            return true;
        }

        private static bool HasSlot(SimDescription creator, ulong id)
        {
            foreach (EnchantmentSlot slot in FairyEnchantments.Slots(creator)) if (slot.Id == id) return true;
            return false;
        }
    }

    // Pre-0.9.11 placeholder accounting. It was never written by gameplay, but old saves still name the type.
    [Persistable]
    internal sealed class FairyEnchantedObject
    {
        internal ulong ObjectId = 0UL;
        internal ulong LotId = 0UL;
        internal List<string> Effects = new List<string>();
    }

    [Persistable]
    internal sealed class EnchantmentRecord
    {
        internal ulong Id;
        internal ulong Group;
        internal string Recipe;
        internal ulong Creator;
        internal ulong ObjectId;
        internal long Expires;
        internal int Uses = -1;
        internal int Emotion = 1;
        internal ulong Holder;
        internal string Shape;

        internal bool SameIdentity(EnchantmentRecord other)
        {
            return other != null && Id == other.Id && Group == other.Group && Creator == other.Creator && Recipe == other.Recipe;
        }

        internal bool KnownRecipe { get { return EnchantmentCatalog.Find(Recipe) != null; } }
        internal bool Permanent { get { return Expires == EnchantmentCatalog.Permanent; } }
        internal bool Lifetime { get { return Expires == EnchantmentCatalog.Lifetime; } }
        internal bool Timed { get { return Expires > 0L; } }

        internal string Encode()
        {
            return string.Join("|", new string[] { Hex(Id), Hex(Group), Recipe, Hex(Creator), Expires.ToString(CultureInfo.InvariantCulture),
                Uses.ToString(CultureInfo.InvariantCulture), Emotion.ToString(CultureInfo.InvariantCulture), Shape ?? string.Empty });
        }

        internal static EnchantmentRecord Decode(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            string[] parts = text.Split('|');
            if (parts.Length != 8) return null;
            EnchantmentRecord record = new EnchantmentRecord();
            long expires;
            int uses, emotion;
            if (!TryHex(parts[0], out record.Id) || !TryHex(parts[1], out record.Group) || !TryHex(parts[3], out record.Creator)
                || !long.TryParse(parts[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out expires)
                || !int.TryParse(parts[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out uses)
                || !int.TryParse(parts[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out emotion)) return null;
            record.Recipe = parts[2];
            record.Expires = expires;
            record.Uses = uses;
            EnchantmentCatalog.NormalizeUses(record);
            record.Emotion = emotion < 0 ? -1 : 1;
            record.Shape = parts[7];
            return record.Id == 0UL || string.IsNullOrEmpty(record.Recipe) ? null : record;
        }

        internal static string Hex(ulong value) { return value.ToString("x", CultureInfo.InvariantCulture); }

        internal static bool TryHex(string text, out ulong value)
        {
            return ulong.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
        }
    }

    internal struct EnchantmentSlot
    {
        internal ulong Id;
        internal ulong Group;
        internal string Recipe;
        internal long Expires;

        internal bool KnownRecipe { get { return EnchantmentCatalog.Find(Recipe) != null; } }

        internal string Encode()
        {
            return EnchantmentRecord.Hex(Id) + "|" + EnchantmentRecord.Hex(Group) + "|" + Recipe + "|"
                + Expires.ToString(CultureInfo.InvariantCulture);
        }

        internal static bool TryDecode(string text, out EnchantmentSlot slot)
        {
            slot = new EnchantmentSlot();
            string[] parts = text == null ? null : text.Split('|');
            if (parts == null || parts.Length != 4) return false;
            slot.Recipe = parts[2];
            return EnchantmentRecord.TryHex(parts[0], out slot.Id) && EnchantmentRecord.TryHex(parts[1], out slot.Group)
                && long.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out slot.Expires)
                && slot.Id != 0UL && !string.IsNullOrEmpty(slot.Recipe);
        }
    }

    internal static class EnchantmentLimits
    {
        internal static int Capacity(PerkRecord perks)
        {
            if (!TinkerPerks.Owns(perks, TinkerPerks.OddJobs)) return 0;
            if (TinkerPerks.Owns(perks, TinkerPerks.Heirlooms)) return -1;
            if (TinkerPerks.Owns(perks, TinkerPerks.MadeToLast)) return 8;
            if (TinkerPerks.Owns(perks, TinkerPerks.StrawIntoGold)) return 6;
            return 4;
        }

        internal static int PerObject(PerkRecord perks, bool relic)
        {
            if (relic && TinkerPerks.Owns(perks, TinkerPerks.StrawIntoGold)) return 3;
            return TinkerPerks.Owns(perks, TinkerPerks.TwiceCharmed) ? 2 : 1;
        }
    }

    internal static class FairyEnchantments
    {
        [PersistableStatic]
        internal static Dictionary<ulong, List<FairyEnchantedObject>> sObjects = new Dictionary<ulong, List<FairyEnchantedObject>>();

        [PersistableStatic]
        internal static List<EnchantmentRecord> sRecords = new List<EnchantmentRecord>();

        [PersistableStatic]
        internal static List<ulong> sEnded = new List<ulong>();

        internal const int EndedMemory = 256;

        internal static List<EnchantmentRecord> Records
        {
            get { if (sRecords == null) sRecords = WorldStateOwnership.Own("enchantRecords", new List<EnchantmentRecord>()); return sRecords; }
        }

        internal static List<ulong> Ended
        {
            get { if (sEnded == null) sEnded = WorldStateOwnership.Own("enchantEnded", new List<ulong>()); return sEnded; }
        }

        internal static void ReconcileWorld(bool transitioning)
        {
            WorldStateOwnership.Reconcile("enchantObjects", ref sObjects, transitioning);
            WorldStateOwnership.Reconcile("enchantRecords", ref sRecords, transitioning);
            WorldStateOwnership.Reconcile("enchantEnded", ref sEnded, transitioning);
            if (sRecords != null) foreach (EnchantmentRecord record in sRecords) EnchantmentCatalog.NormalizeUses(record);
        }

        internal static void Clear()
        {
            sObjects = null;
            sRecords = null;
            sEnded = null;
        }

        internal static int Capacity(PerkRecord perks) { return EnchantmentLimits.Capacity(perks); }

        internal static int PerObject(PerkRecord perks, bool relic) { return EnchantmentLimits.PerObject(perks, relic); }

        internal static List<EnchantmentSlot> Slots(SimDescription creator)
        {
            List<EnchantmentSlot> result = new List<EnchantmentSlot>();
            SpellKnowledgeSkill state = SpellKnowledge.Read(creator, false);
            if (state == null) return result;
            foreach (string text in state.EnchantmentSlots)
            {
                EnchantmentSlot slot;
                if (EnchantmentSlot.TryDecode(text, out slot)) result.Add(slot);
            }
            return result;
        }

        internal static int ActiveCount(ulong creator)
        {
            SimDescription description = SimDescription.Find(creator);
            if (description == null) return 0;
            Dictionary<ulong, bool> groups = new Dictionary<ulong, bool>();
            long now = SimClock.CurrentTicks;
            foreach (EnchantmentSlot slot in Slots(description))
                if (slot.KnownRecipe && (slot.Expires <= 0L || slot.Expires > now)) groups[slot.Group] = true;
            return groups.Count;
        }

        internal static void AddSlot(SimDescription creator, EnchantmentRecord record)
        {
            SpellKnowledgeSkill state = SpellKnowledge.Read(creator, true);
            if (state == null) return;
            RemoveSlot(state, record.Id);
            EnchantmentSlot slot = new EnchantmentSlot();
            slot.Id = record.Id;
            slot.Group = record.Group;
            slot.Recipe = record.Recipe;
            slot.Expires = record.Expires;
            state.EnchantmentSlots.Add(slot.Encode());
        }

        internal static bool RemoveSlot(SimDescription creator, ulong id)
        {
            SpellKnowledgeSkill state = SpellKnowledge.Read(creator, false);
            return state != null && RemoveSlot(state, id);
        }

        private static bool RemoveSlot(SpellKnowledgeSkill state, ulong id)
        {
            List<string> slots = state.EnchantmentSlots;
            for (int i = slots.Count - 1; i >= 0; i--)
            {
                EnchantmentSlot slot;
                if (!EnchantmentSlot.TryDecode(slots[i], out slot) || slot.Id != id) continue;
                slots.RemoveAt(i);
                return true;
            }
            return false;
        }

        internal static void UpdateSlot(SimDescription creator, EnchantmentRecord record)
        {
            SpellKnowledgeSkill state = SpellKnowledge.Read(creator, false);
            if (state != null && RemoveSlot(state, record.Id)) AddSlot(creator, record);
        }

        internal static void RememberEnded(ulong id)
        {
            List<ulong> ended = Ended;
            if (ended.Contains(id)) return;
            ended.Add(id);
            if (ended.Count > EndedMemory) ended.RemoveRange(0, ended.Count - EndedMemory);
        }

        internal static ulong NewId()
        {
            ulong id;
            do
            {
                ulong high = (ulong)(uint)RandomUtil.GetInt(0, int.MaxValue - 1);
                ulong low = (ulong)(uint)RandomUtil.GetInt(0, int.MaxValue - 1);
                id = ((high << 32) | low) ^ (ulong)SimClock.CurrentTicks;
            }
            while (id == 0UL || Find(id) != null);
            return id;
        }

        internal static EnchantmentRecord Find(ulong id)
        {
            foreach (EnchantmentRecord record in Records) if (record != null && record.Id == id) return record;
            return null;
        }
    }
}
