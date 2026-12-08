namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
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

    // The one place enchantments are indexed, expired and placed in context. It has no alarm of its own:
    // Arcana's existing magic upkeep calls Tick, which costs one comparison until a record is due or a refresh beat comes round.
    internal static class EnchantmentRuntime
    {
        internal const int RefreshBeats = 3;
        private const int SearchBackoff = 4;

        private static readonly Dictionary<ulong, List<EnchantmentRecord>> byObject = new Dictionary<ulong, List<EnchantmentRecord>>();
        private static readonly Dictionary<ulong, GameObject> resolved = new Dictionary<ulong, GameObject>();
        private static readonly Dictionary<ulong, Dictionary<string, List<EnchantmentRecord>>> carried = new Dictionary<ulong, Dictionary<string, List<EnchantmentRecord>>>();
        private static readonly Dictionary<ulong, List<EnchantmentRecord>> placed = new Dictionary<ulong, List<EnchantmentRecord>>();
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

        // True while any Sim carries, or any lot holds, a working enchantment; rule readers skip everything otherwise.
        internal static bool HasContext { get { return carried.Count > 0 || placed.Count > 0; } }

        internal static Dictionary<ulong, List<EnchantmentRecord>> Placed { get { return placed; } }

        internal static void Invalidate() { indexed = false; }

        internal static void Clear()
        {
            byObject.Clear();
            resolved.Clear();
            carried.Clear();
            placed.Clear();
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
            byObject.Clear();
            nextDue = long.MaxValue;
            List<EnchantmentRecord> records = FairyEnchantments.Records;
            for (int i = records.Count - 1; i >= 0; i--)
            {
                EnchantmentRecord record = records[i];
                if (record == null || record.Id == 0UL || EnchantmentCatalog.Find(record.Recipe) == null) { records.RemoveAt(i); continue; }
                if (record.Timed && record.Expires < nextDue) nextDue = record.Expires;
                if (record.ObjectId == 0UL) continue;
                List<EnchantmentRecord> list;
                if (!byObject.TryGetValue(record.ObjectId, out list)) byObject[record.ObjectId] = list = new List<EnchantmentRecord>();
                list.Add(record);
            }
            // A finished enchantment must not keep an ordinary live object rooted for the rest of the world session.
            foreach (ulong id in new List<ulong>(resolved.Keys))
                if (!byObject.ContainsKey(id)) resolved.Remove(id);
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

        // Carried effects of an instantiated Sim; empty while Occultist's Bane covers the lot they stand on.
        internal static EnchantmentRecord Carried(Sim sim, string recipe)
        {
            Dictionary<string, List<EnchantmentRecord>> effects;
            if (sim == null || sim.SimDescription == null || !carried.TryGetValue(sim.SimDescription.SimDescriptionId, out effects)) return null;
            List<EnchantmentRecord> records;
            if (!effects.TryGetValue(recipe, out records) || MagicSuppression.OnLot(sim.LotCurrent)) return null;
            // Duplicate sources do not stack; use any still-live source if the previous one moved or expired.
            foreach (EnchantmentRecord record in records)
                if (IsLive(record) && Holds(sim, Resolve(record))) return record;
            return null;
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

        internal static Sim HolderOf(EnchantmentRecord record)
        {
            ulong id;
            if (!holders.TryGetValue(record.Id, out id)) return null;
            SimDescription description = SimDescription.Find(id);
            return description == null ? null : description.CreatedSim;
        }

        internal static EnchantmentState StateOf(EnchantmentRecord record)
        {
            GameObject obj = Resolve(record);
            if (obj == null) return EnchantmentState.Away;
            EnchantmentRecipe recipe = EnchantmentCatalog.Find(record.Recipe);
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
            if (any && SimClock.CurrentTicks >= nextDue && ExpireDue(SimClock.CurrentTicks)) { beat = 0; RefreshNow(); return; }
            if (++beat < RefreshBeats) return;
            beat = 0;
            if (any)
            {
                Refresh(sims);
                EnchantmentEffects.Pulse(sims);
            }
            InstallForTinkers(sims);
        }

        // Called after anything that adds, removes or moves an enchantment, so effects never wait for the next beat.
        internal static void RefreshNow() { RefreshNow(null); }

        internal static void RefreshNow(EnchantTrace trace)
        {
            int started = trace == null ? 0 : System.Environment.TickCount;
            contextRefreshVersion++;
            contextRefreshPending = false;
            try
            {
                Invalidate();
                Refresh(null);
                EnchantmentEffects.Pulse(null);
                JournalBootstrap.RefreshMeter();
            }
            finally
            {
                if (trace != null) trace.Note("full refresh ms=" + unchecked(System.Environment.TickCount-started)
                    + " records=" + FairyEnchantments.Records.Count);
            }
        }

        private static bool ExpireDue(long now)
        {
            bool ended = false;
            List<EnchantmentRecord> due = new List<EnchantmentRecord>();
            foreach (EnchantmentRecord record in FairyEnchantments.Records)
                if (record.Timed && record.Expires <= now) due.Add(record);
            foreach (EnchantmentRecord record in due)
                if (!Promote(record)) { End(record, false); ended = true; }
            Invalidate();
            Index();
            return ended;
        }

        // Made to Last and Family Heirlooms extend what a Fairy has already made, not only new work.
        private static bool Promote(EnchantmentRecord record)
        {
            if (record.Permanent) return false;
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

        // Releases one enchanted object of a creator, including records whose object is in another world right now.
        internal static void ReleaseGroup(SimDescription creator, ulong group) { ReleaseGroup(creator, group, true); }
        internal static void ReleaseGroup(SimDescription creator, ulong group, bool refresh)
        {
            if (creator == null) return;
            foreach (EnchantmentRecord record in new List<EnchantmentRecord>(FairyEnchantments.Records))
                if (record.Creator == creator.SimDescriptionId && record.Group == group) End(record, false);
            SpellKnowledgeSkill state = SpellKnowledge.Read(creator, false);
            if (state != null)
                foreach (EnchantmentSlot slot in FairyEnchantments.Slots(creator))
                {
                    if (slot.Group != group) continue;
                    FairyEnchantments.RemoveSlot(creator, slot.Id);
                    string id = EnchantmentRecord.Hex(slot.Id);
                    if (!state.EnchantmentReleased.Contains(id)) state.EnchantmentReleased.Add(id);
                    if (state.EnchantmentReleased.Count > FairyEnchantments.EndedMemory) state.EnchantmentReleased.RemoveAt(0);
                }
            if (refresh) RefreshNow();
        }

        internal static void Consume(EnchantmentRecord record)
        {
            if (record == null) return;
            if (record.Uses > 0) record.Uses--;
            if (record.Uses == 0) End(record, true);
        }

        internal static EnchantmentRecord Create(Sim creator, GameObject target, EnchantmentRecipe recipe, int emotion, PerkRecord perks)
        { return Create(creator, target, recipe, emotion, perks, true); }
        internal static EnchantmentRecord Create(Sim creator, GameObject target, EnchantmentRecipe recipe, int emotion, PerkRecord perks, bool refresh)
        {
            Index();
            EnchantmentRecord record = new EnchantmentRecord();
            record.Id = FairyEnchantments.NewId();
            List<EnchantmentRecord> existing;
            record.Group = byObject.TryGetValue(target.ObjectId.Value, out existing) && existing.Count > 0 ? existing[0].Group : record.Id;
            record.Recipe = recipe.Id;
            record.Creator = creator.SimDescription.SimDescriptionId;
            record.ObjectId = target.ObjectId.Value;
            record.Expires = EnchantmentCatalog.Expiry(recipe, perks, SimClock.CurrentTicks);
            record.Uses = recipe.Uses;
            record.Emotion = emotion < 0 ? -1 : 1;
            record.Holder = target.InInventory ? creator.SimDescription.SimDescriptionId : 0UL;
            record.Shape = ShapeOf(target);
            FairyEnchantments.Records.Add(record);
            FairyEnchantments.AddSlot(creator.SimDescription, record);
            RemoveEnchantment.Install(target);
            if (record.Holder != 0UL) holders[record.Id] = record.Holder;
            // Add the new record to the existing object index directly. A staged
            // Personal object has no carried effect until pickup completes.
            if (!byObject.TryGetValue(record.ObjectId, out existing)) byObject[record.ObjectId] = existing = new List<EnchantmentRecord>();
            if (!existing.Contains(record)) existing.Add(record);
            resolved[record.ObjectId] = target;
            lastPlaced[record.Id] = IsPlaced(target);
            if (record.Timed && record.Expires < nextDue) nextDue = record.Expires;
            if (refresh) RefreshNow();
            return record;
        }

        internal static string ShapeOf(GameObject obj)
        {
            string shape = (obj.GetType().Name + "/" + (obj.CatalogName ?? string.Empty)).Replace("|", "/");
            return shape.Length > 80 ? shape.Substring(0, 80) : shape;
        }

        private static Sim SimFor(ulong id)
        {
            if (id == 0UL) return null;
            SimDescription description = SimDescription.Find(id);
            return description == null ? null : description.CreatedSim;
        }

        private static bool Holds(Sim sim, GameObject obj)
        {
            return obj != null && !obj.HasBeenDestroyed && obj.InInventory && sim != null && !sim.HasBeenDestroyed && sim.Inventory != null && sim.Inventory.Contains(obj);
        }

        private static Sim LiveKnownHolder(EnchantmentRecord record, GameObject obj)
        {
            if (obj == null || !obj.InInventory) return null;
            Sim holder = HolderOf(record);
            if (Holds(holder, obj)) return holder;
            holder = Sim.ActiveActor;
            if (Holds(holder, obj)) return holder;
            holder = SimFor(record.Holder);
            if (Holds(holder, obj)) return holder;
            holder = SimFor(record.Creator);
            return Holds(holder, obj) ? holder : null;
        }

        internal static bool PersonallyCarried(EnchantmentRecord record, GameObject obj)
        {
            return LiveKnownHolder(record, obj) != null;
        }

        // EA Inventory.SetLotOwner sends the receiving Sim and added GameObject.
        // Defer until inventory insertion has completed; ignore unenchanted objects.
        internal static ListenerAction OnInventoryAdded(Event e)
        {
            Sim sim = e.Actor as Sim;
            GameObject obj = e.TargetObject as GameObject;
            if (sim == null || obj == null || sim.SimDescription == null || !sim.SimDescription.IsGhost || !sim.InWorld)
                return ListenerAction.Keep;
            Index();
            List<EnchantmentRecord> records;
            if (!byObject.TryGetValue(obj.ObjectId.Value, out records)) return ListenerAction.Keep;
            bool relevant = false;
            foreach (EnchantmentRecord record in records)
                if (record.Recipe == "inventory_looking_lively" && IsLive(record))
                {
                    // Instantiation can reinsert an already-owned object after startup. Only
                    // treat an unobserved record as new if its saved owner is different.
                    if (!lastPlaced.ContainsKey(record.Id) && record.Holder == sim.SimDescription.SimDescriptionId) continue;
                    relevant = true; break;
                }
            if (!relevant) return ListenerAction.Keep;
            JournalBootstrap.RunLater(delegate
            {
                if (!Holds(sim, obj)) return;
                EnchantedGhostPresentation.MarkAcquired(sim);
                RefreshNow();
            });
            return ListenerAction.Keep;
        }

        // Called from the existing UI tick at most once per second. Inspect only registered
        // enchanted objects; enqueue simulation work only when placement/carrier changes.
        internal static void WatchContext()
        {
            if (contextRefreshPending || FairyEnchantments.Records.Count == 0) return;
            foreach (EnchantmentRecord record in FairyEnchantments.Records)
            {
                GameObject obj = Resolve(record);
                if (obj == null) continue;
                bool wasPlaced;
                lastPlaced.TryGetValue(record.Id, out wasPlaced);
                bool isPlaced = IsPlaced(obj);
                Sim previous = HolderOf(record);
                Sim current = LiveKnownHolder(record, obj);
                bool changed = wasPlaced != isPlaced || previous != current;
                if (!changed && isPlaced && EnchantmentCatalog.Find(record.Recipe).Household)
                {
                    List<EnchantmentRecord> list;
                    changed = !placed.TryGetValue(obj.LotCurrent.LotId, out list) || !list.Contains(record);
                }
                if (!changed) continue;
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
                break;
            }
        }

        // Finds who carries an item, trying the last known carrier and the creator before any wider search.
        private static Sim FindHolder(EnchantmentRecord record, GameObject obj, ref Sim[] sims)
        {
            Sim hint = SimFor(record.Holder);
            if (Holds(hint, obj)) return hint;
            Sim maker = SimFor(record.Creator);
            if (Holds(maker, obj)) return maker;
            if (Holds(Sim.ActiveActor, obj)) return Sim.ActiveActor;
            int wait;
            if (searchWait.TryGetValue(record.Id, out wait) && wait > 0) { searchWait[record.Id] = wait - 1; return null; }
            if (sims == null) sims = Sims3.Gameplay.Queries.GetObjects<Sim>();
            foreach (Sim sim in sims)
                if (Holds(sim, obj)) { searchWait.Remove(record.Id); return sim; }
            searchWait[record.Id] = SearchBackoff;
            return null;
        }

        // Rebuilds where every enchantment currently is. Objects that cannot be found stay enchanted;
        // only an object seen destroyed while it was somewhere this world still owns is let go.
        private static void Refresh(Sim[] sims)
        {
            Index();
            carried.Clear();
            placed.Clear();
            baneLots.Clear();
            List<EnchantmentRecord> destroyed = new List<EnchantmentRecord>();
            Dictionary<ulong, bool> creators = new Dictionary<ulong, bool>();
            Dictionary<ulong, List<string>> held = new Dictionary<ulong, List<string>>();
            Dictionary<ulong, bool> gone = new Dictionary<ulong, bool>();
            foreach (KeyValuePair<ulong, GameObject> entry in resolved)
                if (entry.Value == null || entry.Value.HasBeenDestroyed) gone[entry.Key] = true;
            foreach (ulong id in gone.Keys) resolved.Remove(id);
            foreach (EnchantmentRecord record in FairyEnchantments.Records)
            {
                creators[record.Creator] = true;
                if (gone.ContainsKey(record.ObjectId))
                {
                    bool wasPlaced;
                    lastPlaced.TryGetValue(record.Id, out wasPlaced);
                    Sim lastHolder = HolderOf(record);
                    if (wasPlaced || (lastHolder != null && !lastHolder.HasBeenDestroyed)) destroyed.Add(record);
                    continue;
                }
                GameObject obj = Resolve(record);
                if (obj == null) continue;
                RemoveEnchantment.Install(obj);
                if (IsPlaced(obj))
                {
                    lastPlaced[record.Id] = true;
                    holders.Remove(record.Id);
                    searchWait.Remove(record.Id);
                    EnchantmentRecipe recipe = EnchantmentCatalog.Find(record.Recipe);
                    if (!recipe.Household) continue;
                    List<EnchantmentRecord> list;
                    if (!placed.TryGetValue(obj.LotCurrent.LotId, out list)) placed[obj.LotCurrent.LotId] = list = new List<EnchantmentRecord>();
                    list.Add(record);
                    if (record.Recipe == MagicSuppression.Bane) baneLots[obj.LotCurrent.LotId] = true;
                    continue;
                }
                bool previouslyPlaced;
                lastPlaced.TryGetValue(record.Id, out previouslyPlaced);
                Sim previousHolder = HolderOf(record);
                lastPlaced[record.Id] = false;
                if (!obj.InInventory) { holders.Remove(record.Id); searchWait.Remove(record.Id); continue; }
                Sim holder = FindHolder(record, obj, ref sims);
                if (holder == null) { holders.Remove(record.Id); continue; }
                if (record.Recipe == "inventory_looking_lively" && (previouslyPlaced || (previousHolder != null && previousHolder != holder)))
                    EnchantedGhostPresentation.MarkAcquired(holder);
                holders[record.Id] = holder.SimDescription.SimDescriptionId;
                record.Holder = holder.SimDescription.SimDescriptionId;
                record.Shape = ShapeOf(obj);
                List<string> snapshot;
                if (!held.TryGetValue(record.Holder, out snapshot)) held[record.Holder] = snapshot = new List<string>();
                snapshot.Add(record.Encode());
                if (EnchantmentCatalog.Find(record.Recipe).Household) continue;
                Dictionary<string, List<EnchantmentRecord>> effects;
                if (!carried.TryGetValue(record.Holder, out effects)) carried[record.Holder] = effects = new Dictionary<string, List<EnchantmentRecord>>();
                List<EnchantmentRecord> sources;
                if (!effects.TryGetValue(record.Recipe, out sources)) effects[record.Recipe] = sources = new List<EnchantmentRecord>();
                sources.Add(record);
            }
            foreach (EnchantmentRecord record in destroyed) End(record, false);
            Snapshot(held);
            foreach (ulong id in creators.Keys) Reconcile(SimDescription.Find(id));
            foreach (EnchantmentRecord record in new List<EnchantmentRecord>(FairyEnchantments.Records)) Promote(record);
            if (destroyed.Count > 0) Invalidate();
        }

        // Each carrier keeps a copy of what they hold. The game re-creates carried items when a Sim travels or leaves
        // and later re-enters the world, and this copy is how Adopt finds the enchantment again afterwards.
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
            // Keep unresolved travel records until there is evidence that they ended or their
            // object is present elsewhere. In particular, ambiguous same-model arrivals must
            // not be silently assigned to a different object or deleted by the next refresh.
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
                if (current == null && creator != null && !HasSlot(creator, pending.Id)) continue;
                if (Resolve(current) != null || (pending.Timed && pending.Expires <= SimClock.CurrentTicks)) continue;
                state.EnchantmentCarried.Add(value);
                included[pending.Id] = true;
            }
        }

        private static bool Same(List<string> a, List<string> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;
            return true;
        }

        // Lines up a present creator's own slots with this world's records.
        internal static void Reconcile(SimDescription creator)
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
                state.EnchantmentReleased.Remove(text);
            }
            if (creator.IsDead) Bereave(creator);
            Dictionary<ulong, bool> slotted = new Dictionary<ulong, bool>();
            foreach (EnchantmentSlot slot in FairyEnchantments.Slots(creator))
            {
                if (FairyEnchantments.Ended.Remove(slot.Id) || SlotLapsed(slot, id)) { FairyEnchantments.RemoveSlot(creator, slot.Id); continue; }
                slotted[slot.Id] = true;
            }
            foreach (EnchantmentRecord record in new List<EnchantmentRecord>(FairyEnchantments.Records))
            {
                if (record.Creator != id) continue;
                bool here = Resolve(record) != null;
                if (here && !slotted.ContainsKey(record.Id)) FairyEnchantments.AddSlot(creator, record);
                else if (!here && !slotted.ContainsKey(record.Id)) End(record, false);
            }
        }

        // A timed slot only lapses on its own when nothing could have extended it.
        private static bool SlotLapsed(EnchantmentSlot slot, ulong creator)
        {
            if (slot.Expires <= 0L || slot.Expires > SimClock.CurrentTicks || FairyEnchantments.Find(slot.Id) != null) return false;
            PerkRecord perks = FairyProgressStore.Ledger.ReadCommitted(creator);
            return !TinkerPerks.Owns(perks, TinkerPerks.MadeToLast) && !TinkerPerks.Owns(perks, TinkerPerks.Heirlooms);
        }

        // Lifetime work fades with its maker unless Family Heirlooms made it permanent.
        internal static void Bereave(SimDescription creator)
        {
            if (creator == null || !creator.IsDead) return;
            bool heirlooms = TinkerPerks.Owns(FairyProgressStore.Ledger.ReadCommitted(creator.SimDescriptionId), TinkerPerks.Heirlooms);
            foreach (EnchantmentRecord record in new List<EnchantmentRecord>(FairyEnchantments.Records))
            {
                if (record.Creator != creator.SimDescriptionId || record.Permanent) continue;
                if (heirlooms) record.Expires = EnchantmentCatalog.Permanent;
                else if (record.Lifetime) End(record, false);
            }
            Invalidate();
        }

        private static void InstallForTinkers(Sim[] sims)
        {
            if (sims == null) sims = Sims3.Gameplay.Queries.GetObjects<Sim>();
            foreach (Sim sim in sims)
            {
                if (sim == null || sim.HasBeenDestroyed || sim.Inventory == null || !FairyPower.IsFairy(sim)) continue;
                if (EnchantmentCatalog.UnlockedTier(FairyProgressStore.Ledger.ReadCommitted(sim.SimDescription.SimDescriptionId)) < 0) continue;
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
                // An earlier copy is kept while its object cannot be seen at all, rather than forgotten mid-departure.
                foreach (string text in current ?? new List<string>())
                {
                    EnchantmentRecord earlier = EnchantmentRecord.Decode(text);
                    if (earlier == null || listed.ContainsKey(earlier.Id) || FairyEnchantments.Ended.Contains(earlier.Id)) continue;
                    if (Resolve(FairyEnchantments.Find(earlier.Id)) == null) result.Add(text);
                }
                return result;
            }
            catch (ResetException)
            {
                throw;
            }
            catch (Exception error)
            {
                JournalBootstrap.ReportOnce("Packing enchanted items for travel", error);
                return current ?? new List<string>();
            }
        }

        // Rebinds enchanted items that arrived with a Sim. The same record ID is reused, so arriving home never duplicates it.
        internal static void Adopt(Sim sim)
        {
            if (sim == null || sim.HasBeenDestroyed || sim.SimDescription == null || sim.Inventory == null) return;
            SpellKnowledgeSkill state = SpellKnowledge.Read(sim.SimDescription, false);
            if (state == null || (state.EnchantmentCarried.Count == 0 && state.EnchantmentSlots.Count == 0 && state.EnchantmentReleased.Count == 0)) return;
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
                    if (Resolve(existing) != null) continue;
                    SimDescription maker = SimDescription.Find(incoming.Creator);
                    if (existing == null && maker != null && !HasSlot(maker, incoming.Id)) continue;
                    GameObject match;
                    if (!groups.TryGetValue(incoming.Group, out match))
                    {
                        match = null;
                        foreach (GameObject item in items)
                            if (item != null && !item.HasBeenDestroyed && !byObject.ContainsKey(item.ObjectId.Value) && !groups.ContainsValue(item)
                                && ShapeOf(item) == incoming.Shape)
                            {
                                if (match != null) { match = null; break; }
                                match = item;
                            }
                        groups[incoming.Group] = match;
                    }
                    if (match == null) continue;
                    EnchantmentRecord target = existing ?? incoming;
                    target.ObjectId = match.ObjectId.Value;
                    target.Holder = sim.SimDescription.SimDescriptionId;
                    target.Expires = incoming.Expires;
                    target.Uses = incoming.Uses;
                    if (existing == null) FairyEnchantments.Records.Add(incoming);
                    EnchantObject.Install(match);
                    RemoveEnchantment.Install(match);
                    Invalidate();
                    Index();
                }
            }
            Reconcile(sim.SimDescription);
            RefreshNow();
        }

        private static bool HasSlot(SimDescription creator, ulong id)
        {
            foreach (EnchantmentSlot slot in FairyEnchantments.Slots(creator)) if (slot.Id == id) return true;
            return false;
        }

    }
}

namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::System.Globalization;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;

    // Pre-0.9.11 placeholder accounting. It was never written by gameplay, but old saves still name the type.
    [Persistable]
    internal sealed class FairyEnchantedObject
    {
        internal ulong ObjectId = 0UL;
        internal ulong LotId = 0UL;
        internal List<string> Effects = new List<string>();
    }

    // One enchantment on one object. Records on the same object share a Group, which is what the Fairy's limit counts.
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

        internal bool Permanent { get { return Expires == EnchantmentCatalog.Permanent; } }
        internal bool Lifetime { get { return Expires == EnchantmentCatalog.Lifetime; } }
        internal bool Timed { get { return Expires > 0L; } }

        // Compact form used by travel and by the creator's slot list; it must stay well under the import length cap.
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
            record.Emotion = emotion < 0 ? -1 : 1;
            record.Shape = parts[7];
            return record.Id == 0UL || EnchantmentCatalog.Find(record.Recipe) == null ? null : record;
        }

        internal static string Hex(ulong value) { return value.ToString("x", CultureInfo.InvariantCulture); }

        internal static bool TryHex(string text, out ulong value)
        {
            return ulong.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
        }
    }

    // A creator's own copy of what they sustain. It lives on the Fairy's saved skill, so it travels with them
    // and keeps the Active Enchantments count right while the objects themselves are elsewhere.
    internal struct EnchantmentSlot
    {
        internal ulong Id;
        internal ulong Group;
        internal string Recipe;
        internal long Expires;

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
                && EnchantmentCatalog.Find(slot.Recipe) != null;
        }
    }

    // The Tinker limits on their own, free of game types.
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

        // Every enchantment bound to an object that belongs to this save's world.
        [PersistableStatic]
        internal static List<EnchantmentRecord> sRecords = new List<EnchantmentRecord>();

        // Records that ended here while their creator was away, so the creator's slot can be freed on return.
        [PersistableStatic]
        internal static List<ulong> sEnded = new List<ulong>();

        internal const int EndedMemory = 256;

        internal static List<EnchantmentRecord> Records
        {
            get { if (sRecords == null) sRecords = new List<EnchantmentRecord>(); return sRecords; }
        }

        internal static List<ulong> Ended
        {
            get { if (sEnded == null) sEnded = new List<ulong>(); return sEnded; }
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

        // Each enchanted object counts once, wherever it currently is.
        internal static int ActiveCount(ulong creator)
        {
            SimDescription description = SimDescription.Find(creator);
            if (description == null) return 0;
            Dictionary<ulong, bool> groups = new Dictionary<ulong, bool>();
            long now = SimClock.CurrentTicks;
            foreach (EnchantmentSlot slot in Slots(description))
                if (slot.Expires <= 0L || slot.Expires > now) groups[slot.Group] = true;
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

        // Unique within a save and across travel: the creation time plus two random halves.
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
