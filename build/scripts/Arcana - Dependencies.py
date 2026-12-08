"""Arcana build: dependencies responsibilities."""
import re
import struct
from dataclasses import dataclass
import hashlib
import json
import os
import sys
from itertools import chain
from pathlib import Path
from tempfile import TemporaryDirectory
from arcana_packaging import S3SA, index, read

# Native API metadata and contracts
PUBLIC, NESTED_PUBLIC, METHOD_PUBLIC = 1, 2, 6
CLR_V2 = b"v2.0.50727"


def metadata(data):
    if len(data) < 512 or data[:2] != b"MZ":
        raise ValueError("not a PE image")
    pe = struct.unpack_from("<I", data, 0x3C)[0]
    if data[pe:pe + 4] != b"PE\0\0":
        raise ValueError("invalid PE signature")
    machine, sections = struct.unpack_from("<HH", data, pe + 4)
    optional_size = struct.unpack_from("<H", data, pe + 20)[0]
    optional = pe + 24
    magic = struct.unpack_from("<H", data, optional)[0]
    if (machine, magic) != (0x14C, 0x10B):
        raise ValueError("expected an x86 or AnyCPU managed PE32 assembly")
    if optional_size < 96 + 15 * 8:
        raise ValueError("no CLR directory")
    clr = struct.unpack_from("<I", data, optional + 96 + 14 * 8)[0]
    if not clr:
        raise ValueError("PE image is not managed")
    spans = [struct.unpack_from("<IIII", data, optional + optional_size + i * 40 + 8)
             for i in range(sections)]

    def offset(rva):
        for virtual_size, start, raw_size, raw in spans:
            if start <= rva < start + max(virtual_size, raw_size):
                result = rva - start + raw
                if rva - start < raw_size and result < len(data):
                    return result
        raise ValueError("PE RVA outside file data")

    base = offset(struct.unpack_from("<I", data, offset(clr) + 8)[0])
    if data[base:base + 4] != b"BSJB":
        raise ValueError("invalid CLR metadata signature")
    length = struct.unpack_from("<I", data, base + 12)[0]
    version = data[base + 16:base + 16 + length].rstrip(b"\0")
    if version != CLR_V2:
        raise ValueError("expected CLR v2 metadata, got " + repr(version))
    position = base + 16 + ((length + 3) & ~3)
    stream_count = struct.unpack_from("<H", data, position + 2)[0]
    position += 4
    streams = {}
    for _ in range(stream_count):
        start, size = struct.unpack_from("<II", data, position)
        end = data.index(b"\0", position + 8)
        name = data[position + 8:end].decode("ascii")
        if base + start + size > len(data):
            raise ValueError("truncated CLR metadata stream " + name)
        streams[name] = base + start
        position = (end + 4) & ~3
    table = streams.get("#~", streams.get("#-"))
    if table is None or "#Strings" not in streams:
        raise ValueError("missing metadata tables or string heap")
    return table, streams["#Strings"]


def module_name(data):
    table, strings = metadata(data)
    valid = struct.unpack_from("<Q", data, table + 8)[0]
    if not valid & 1 or struct.unpack_from("<I", data, table + 24)[0] != 1:
        raise ValueError("expected one Module metadata row")
    first_row = table + 24 + 4 * bin(valid).count("1")
    string_size = 4 if data[table + 6] & 1 else 2
    position = strings + int.from_bytes(data[first_row + 2:first_row + 2 + string_size], "little")
    end = data.index(b"\0", position)
    name = data[position:end].decode("utf-8")
    if not re.fullmatch(r"[\w.\-]+\.dll", name, re.IGNORECASE):
        raise ValueError("invalid .NET module name: " + repr(name))
    return name


@dataclass
class TypeInfo:
    flags: int
    fields: dict
    methods: dict

    def public_member(self, name):
        return (self.fields.get(name) == METHOD_PUBLIC
                or any(METHOD_PUBLIC in self.methods.get(prefix + name, ())
                       for prefix in ("", "get_", "set_", "add_", "remove_")))


def read_types(data):
    table, strings = metadata(data)
    heap = data[table + 6]
    valid = struct.unpack_from("<Q", data, table + 8)[0]
    cursor, rows = table + 24, {}
    for number in range(64):
        if valid >> number & 1:
            rows[number] = struct.unpack_from("<I", data, cursor)[0]
            cursor += 4
    count = lambda number: rows.get(number, 0)
    string_size, guid_size, blob_size = (4 if heap & bit else 2 for bit in (1, 2, 4))

    def index(*tables):
        return 4 if max(count(t) for t in tables) >= 0x10000 else 2

    def coded(bits, tables):
        return 4 if max(count(t) for t in tables) >= 1 << (16 - bits) else 2

    scope, extends = coded(2, [0, 0x1A, 0x23, 1]), coded(2, [2, 1, 0x1B])
    parent = coded(3, [2, 1, 0x1A, 6, 0x1B])
    sizes = {0: 2 + string_size + 3 * guid_size, 1: scope + 2 * string_size,
             2: 4 + 2 * string_size + extends + index(4) + index(6), 3: index(4), 4: 2 + string_size + blob_size,
             5: index(6), 6: 4 + 2 + 2 + string_size + blob_size + index(8), 7: index(8), 8: 4 + string_size,
             9: index(2) + extends, 10: parent + string_size + blob_size}
    offsets, cursor = {}, cursor
    for number in range(11):
        offsets[number] = cursor
        cursor += sizes[number] * count(number)

    def read(where, size):
        return int.from_bytes(data[where:where + size], "little")

    def text(number):
        end = data.index(b"\0", strings + number)
        return data[strings + number:end].decode("utf8", "replace")

    starts = []
    for i in range(count(2)):
        row = offsets[2] + i * sizes[2]
        flags = read(row, 4)
        name, namespace = text(read(row + 4, string_size)), text(read(row + 4 + string_size, string_size))
        first_field = read(row + 4 + 2 * string_size + extends, index(4))
        first_method = read(row + 4 + 2 * string_size + extends + index(4), index(6))
        starts.append((namespace, name, flags, first_field, first_method))

    types = {}
    for i, (namespace, name, flags, first_field, first_method) in enumerate(starts):
        last_field = starts[i + 1][3] if i + 1 < len(starts) else count(4) + 1
        last_method = starts[i + 1][4] if i + 1 < len(starts) else count(6) + 1
        fields, methods = {}, {}
        for field in range(first_field, last_field):
            row = offsets[4] + (field - 1) * sizes[4]
            fields[text(read(row + 2, string_size))] = read(row, 2) & 7
        for method in range(first_method, last_method):
            row = offsets[6] + (method - 1) * sizes[6]
            member = text(read(row + 8, string_size))
            methods.setdefault(member, set()).add(read(row + 6, 2) & 7)
        types[(namespace, name, i)] = TypeInfo(flags, fields, methods)
    return types


def find(found, qualified, allow_private_nested=False):
    owner, _, nested = qualified.partition("/")
    namespace, _, name = owner.rpartition(".")
    for assembly in found.values():
        for (ns, nm, i), value in assembly.items():
            if (ns, nm) == (namespace, name):
                if not nested:
                    return value
                step = i + 1
                following = {k[2]: (k, v) for k, v in assembly.items()}
                while step in following and following[step][0][0] == "":
                    (_, nm2, _), value2 = following[step]
                    if nm2 == nested and (allow_private_nested or value2.flags & 7 == NESTED_PUBLIC):
                        return value2
                    step += 1
    return None


def require_ui_contract(ui_types):
    types = {"UI": ui_types}
    modal = find(types, "Sims3.UI.ModalDialog")
    if modal is None or modal.methods.get("EndDialog") not in ({4}, {5}):
        raise ValueError("UI.dll has the wrong ModalDialog.EndDialog access. "
                         "Use the original Sims 3 1.67.2 game assembly; older publicized references are incompatible.")

    bindings = (
        ("Hud.HudController", "get_Instance add_InfoStateChange remove_InfoStateChange", ""),
        ("Hud.SimologyPanel", "get_Instance", ""),
        ("Hud.SimDisplay", "get_Instance", "mMagicMotiveBarWindow mMagicMotiveSizeControlWin mMagicMotiveSizeReferenceWin"),
        ("WindowBase", "get_WinHandle add_InternalWindowShutdown remove_InternalWindowShutdown", ""),
        ("UIManager", "GetDrawableProperty", ""),
        ("Layout", "get_LayoutHandle", ""),
        ("UIImage", "get_UIImageHandle", ""),
        ("ModalDialog", "", "mPauseMode"),
    )
    for owner, methods, fields in bindings:
        info = find(types, "Sims3.UI." + owner)
        if info is None:
            raise ValueError("UI.dll is missing Sims3.UI." + owner)
        missing = (set(methods.split()) - info.methods.keys()) | (set(fields.split()) - info.fields.keys())
        if missing:
            raise ValueError("UI.dll is missing " + owner + "." + ", ".join(sorted(missing)))
    window = find(types, "Sims3.UI.WindowBase")
    if any(window.methods.get(accessor) != {METHOD_PUBLIC}
           for accessor in ("add_AreaChange", "remove_AreaChange")):
        raise ValueError("UI.dll lacks the public WindowBase.AreaChange event")


def require_genie_contract(gameplay_types):
    types = {"Sims3GameplaySystems": gameplay_types}
    points = find(types, "Sims3.Gameplay.ActorSystems.OccultMagicPointSystem")
    if points is None or not {"mMaxMagicPoints", "mCurrentMagicPointValue", "mPowerShortageBuff", "mPowerFailureBuff"} <= points.fields.keys():
        raise ValueError("Sims3GameplaySystems.dll is missing the native Genie magic point fields")
    genie = "Sims3.Gameplay.ActorSystems.OccultGenie"
    bindings = [(genie, "get_MagicPoints", ""), ("Sims3.Gameplay.Actors.Sim", "PlaySoloAnimation", ""),
                ("Sims3.Gameplay.Interactions.InteractionInstance", "get_SelectedObjects set_SelectedObjects", "")]
    bindings += [(genie + "/" + name, "", "Singleton")
                 for name in ("CleanSim", "SummonFood", "EnchantHouse", "RemoveSim", "EnsorcelInteraction", "ReleaseSim")]
    bindings += [(genie + "/RemoveSim", "", "kLTRHitFromRemoving"),
                 ("Sims3.Gameplay.ActorSystems.BuffInstance", "get_TimeoutCount set_TimeoutCount", ""),
                 ("Sims3.Gameplay.ActorSystems.BuffNames", "", "Ensorcelled"),
                 ("Sims3.Gameplay.Utilities.SimClock", "get_CurrentTicks ConvertToTicks", ""),
                 ("Sims3.Gameplay.Socializing.Relationship", "Get get_LTR", ""),
                 ("Sims3.Gameplay.Socializing.LongTermRelationship", "UpdateLiking", ""),
                 ("Sims3.Gameplay.Skills.Skill", "get_SkillOwner", ""),
                 ("Sims3.Gameplay.Actors.Sim", "get_LotHome", ""),
                 ("Sims3.Gameplay.Interactions.ImmediateInteraction`2", "", ""),
                 ("Sims3.Gameplay.Interactions.ImmediateInteractionDefinition`3", "", "")]
    for owner, methods, fields in bindings:
        info = find(types, owner, allow_private_nested=True)
        missing = None if info is None else (set(methods.split()) - info.methods.keys()) | (set(fields.split()) - info.fields.keys())
        if info is None or missing:
            raise ValueError("Sims3GameplaySystems.dll is missing " + owner + ("." + ", ".join(sorted(missing)) if missing else ""))


def require_witch_contract(gameplay_types):
    types = {"Sims3GameplaySystems": gameplay_types}
    wand = "Sims3.Gameplay.Objects.Alchemy.MagicWand"
    bindings = [
        (wand + "/CastSpell", "AdditionalInteractionPreparation EpicFailureAllowed ShowSuccessVfx",
         "mJig mWand mSpellEffect mHitEffect mSpellCastingSucceeded mSpellCastingEpiclyFailed "
         "kCloseEnoughToPlaceJig kDistanceToForceRouteAway"),
        (wand + "/BeTargetOfSpell", "set_Caster set_Jig", "Singleton"),
        ("Sims3.Gameplay.Interactions.InteractionInstance", "", "mSkillMultipliers"),
        ("Sims3.Gameplay.Autonomy.MotiveTuning", "", "mBuffTriggers mMotiveDecayCurve"),
    ]
    bindings += [
        (wand, "DrainMotive get_MotiveDrainMultiplier", "kMoonPhaseMotiveDrainMultiplier kFamiliarMotiveMultiplier"),
        ("Sims3.Gameplay.Objects.Alchemy.MagicHands", "", "kMotiveDrainMultiplier"),
        ("Sims3.Gameplay.ActorSystems.TraitFunctions/ConjureApple", "", "Singleton"),
        ("Sims3.Gameplay.Autonomy.InteractionTuning", "", "mTradeoff"),
        ("Sims3.Gameplay.Autonomy.Tradeoff", "", "mOutputs"),
        ("Sims3.Gameplay.Autonomy.CommodityChange", "get_Commodity", "mActualValue"),
        ("Sims3.Gameplay.Interactions.InteractionInstance", "", "InteractionObjectPair"),
        ("Sims3.Gameplay.Actors.Sim", "", "SoloInteractions"),
        ("Sims3.Gameplay.UI.HudModel", "FlashMagicMotiveBar", "MagicMotiveChanged"),
        (wand + "/CastFireBlast", "OnSpellSuccess OnSpellEpicFailure", "Singleton"),
        (wand + "/CastToadify", "OnSpellSuccess OnSpellEpicFailure", "Singleton"),
        (wand + "/CastSpell", "CommonSpellTests", ""),
        ("Sims3.Gameplay.ActorSystems.Posture", "AllowsNormalSocials", ""),
        ("Sims3.Gameplay.CAS.SimDescription", "get_IsEP11Bot get_ShowSocialsOnSim get_IsZombie get_ChildOrBelow get_IsPet get_IsGhost get_IsPregnant",
         "AssignedRole"),
        ("Sims3.Gameplay.Actors.Sim", "get_CanBeSocializedWith get_Service get_CurrentInteraction", ""),
        ("Sims3.Gameplay.Socializing.SocialComponent", "IsInServicePreventingSocialization", ""),
        ("Sims3.Gameplay.Socializing.IPreventSocialization", "SocializationAllowed", ""),
        ("Sims3.Gameplay.ActorSystems.BuffManager", "HasElement HasAnyElement", ""),
        ("Sims3.Gameplay.ActorSystems.OccultManager", "HasAnyOccultType HasOccultType", ""),
        ("Sims3.Gameplay.Utilities.Localization", "LocalizeString", ""),
        ("Sims3.Gameplay.Skills.Skill/NonPersistableSkillData", "",
         "Name Description ThoughtBalloonTopicString Commodity MaxSkillLevel PointsForNextLevel LevelUpStrings"),
        ("Sims3.Gameplay.Skills.SkillManager", "StartSkillGain StopSkillGain ShowSkillMeter HideSkillMeter", ""),
        ("Sims3.Gameplay.Inventory", "FindAll TryToAdd TryToRemove", ""),
        ("Sims3.Gameplay.Abstracts.GameObject", "get_Value get_PurchasedPrice get_Cost", "mPurchasedPrice mIntPrice"),
        ("Sims3.Gameplay.Controllers.FireManager", "UnregisterFire NotifyPlayerOfFireOnLot", "mHouseholdValuePreFire"),
        ("Sims3.Gameplay.GlobalFunctions", "CreateObject", ""),
        ("Sims3.Gameplay.Interactions.InteractionGameObjectHit`2", "Init GetInteractionParameters", "Hit"),
        ("Sims3.Gameplay.Core.FailureObject", "", ""),
        ("Sims3.Gameplay.Core.LotManager", "GetLotAtPoint", ""),
        ("Sims3.Gameplay.Core.Lot", "get_LotId", ""),
        ("Sims3.Gameplay.Interfaces.ISculptureFrozenSim", "GetFrozenSim", ""),
        ("Sims3.Gameplay.ObjectComponents.UpgradableComponent", "get_Unbreakable", ""),
        ("Sims3.Gameplay.ObjectComponents.RepairableComponent", "get_Broken HasChanceOfBreaking", ""),
        ("Sims3.Gameplay.Interfaces.ITelevision", "get_HasAllChannels", ""),
        ("Sims3.Gameplay.Abstracts.GameObject", "GetContainedObject get_UpgradableComponent get_Repairable", ""),
        ("Sims3.Gameplay.Interactions.InteractionInstance", "RunInteraction GetInteractionParameters GetIconKey", ""),
        ("Sims3.Gameplay.ActorSystems.InteractionQueue", "GetCurrentInteraction PushRunningInteraction", ""),
    ]
    for native in NATIVE_DRAINS:
        bindings.append((wand + "/" + native, "", "Singleton"))
    for native in set(NATIVE_DRAINS.values()):
        bindings.append((wand + "/" + native, "", "kMotiveDrain"))
    for spell in ("GoodLuckCharm", "LoveCharm", "IceBlast", "SunlightCharm", "PestilenceCurse", "HauntingCurse"):
        bindings.append((wand + "/Cast" + spell,
                         "get_TypeOfSpell get_JazzStateName get_SuccessVfxName get_EpicFailVfxName get_HitVfxName "
                         "OnSpellSuccess OnSpellEpicFailure", "Singleton kMotiveDrain"))
    for owner, methods, fields in bindings:
        info = find(types, owner, allow_private_nested=True)
        if info is None:
            raise ValueError("Sims3GameplaySystems.dll is missing " + owner)
        missing = (set(methods.split()) - info.methods.keys()) | (set(fields.split()) - info.fields.keys())
        if missing:
            raise ValueError("Sims3GameplaySystems.dll is missing " + owner + "." + ", ".join(sorted(missing)))


NATIVE_DRAINS = {
    "CastFireBlast": "CastFireBlast", "CastFireBlastTerrain": "CastFireBlast", "CastFireBlastOnStatue": "CastFireBlast",
    "CastIceBlastTerrain": "CastIceBlast", "CastIceBlastPlumbing": "CastIceBlast", "CastSunlightCharmOnStatue": "CastSunlightCharm",
    "CastToadify": "CastToadify", "CastMotiveCharm": "CastMotiveCharm", "CastMotiveCurse": "CastMotiveCurse",
    "CastConvert": "CastConvert", "CastRestoration": "CastRestoration", "CastReanimate": "CastReanimate",
}


def require_station_contract(objects_types):
    types = {"Sims3GameplayObjects": objects_types}
    station = "Sims3.Gameplay.Objects.Alchemy.AlchemyStation"
    bindings = (
        (station, "OnStartup StartLitCandlesVFX StopLitCandlesVFX FireOneShotCandleExtinguishVFX", ""),
        (station + "/ResearchAlchemy", "Run Cleanup", "Singleton"),
        (station + "/MixPotion", "", "Singleton"),
    )
    for owner, methods, fields in bindings:
        info = find(types, owner, allow_private_nested=True)
        if info is None:
            raise ValueError("Sims3GameplayObjects.dll is missing " + owner)
        missing = (set(methods.split()) - info.methods.keys()) | (set(fields.split()) - info.fields.keys())
        if missing:
            raise ValueError("Sims3GameplayObjects.dll is missing " + owner + "." + ", ".join(sorted(missing)))


# CLR metadata reader
CODED = {"TypeDefOrRef":(2,[2,1,0x1B]),"HasConstant":(2,[4,8,0x17]),"HasCustomAttribute":(5,[6,4,1,2,8,9,10,0,0x0E,0x17,0x14,0x11,0x1A,0x1B,0x20,0x23,0x26,0x27,0x28]),
 "HasFieldMarshal":(1,[4,8]),"HasDeclSecurity":(2,[2,6,0x20]),"MemberRefParent":(3,[2,1,0x1A,6,0x1B]),"HasSemantics":(1,[0x14,0x17]),"MethodDefOrRef":(1,[6,10]),
 "MemberForwarded":(1,[4,6]),"Implementation":(2,[0x26,0x23,0x27]),"CustomAttributeType":(3,[0,0,6,10,0]),"ResolutionScope":(2,[0,0x1A,0x23,1]),"TypeOrMethodDef":(1,[2,6])}
SCHEMA = {0x00:"2 S G G G",0x01:"c:ResolutionScope S S",0x02:"4 S S c:TypeDefOrRef t:04 t:06",0x03:"t:04",0x04:"2 S B",0x05:"t:06",0x06:"4 2 2 S B t:08",0x07:"t:08",0x08:"2 2 S",
 0x09:"t:02 c:TypeDefOrRef",0x0A:"c:MemberRefParent S B",0x0B:"2 c:HasConstant B",0x0C:"c:HasCustomAttribute c:CustomAttributeType B",0x0D:"c:HasFieldMarshal B",0x0E:"2 c:HasDeclSecurity B",
 0x0F:"2 4 t:02",0x10:"4 t:04",0x11:"B",0x12:"t:02 t:14",0x13:"t:14",0x14:"2 S c:TypeDefOrRef",0x15:"t:02 t:17",0x16:"t:17",0x17:"2 S B",0x18:"2 t:06 c:HasSemantics",
 0x19:"t:02 c:MethodDefOrRef c:MethodDefOrRef",0x1A:"S",0x1B:"B",0x1C:"2 c:MemberForwarded S t:1A",0x1D:"4 t:04",0x1E:"4 4",0x1F:"4",0x20:"4 2 2 2 2 4 B S S",0x21:"4 t:20",0x22:"4 4 4 t:20",
 0x23:"2 2 2 2 4 B S S B",0x24:"4 t:23",0x25:"4 4 4 t:23",0x26:"4 S B",0x27:"4 4 S S c:Implementation",0x28:"4 4 S c:Implementation",0x29:"t:02 t:02",0x2A:"2 2 c:TypeOrMethodDef S",0x2B:"c:MethodDefOrRef B",0x2C:"t:2A c:TypeDefOrRef"}

class Module:
    def __init__(self, path):
        d = self.d = open(path, "rb").read()
        pe = struct.unpack_from("<I", d, 0x3C)[0]
        nsec = struct.unpack_from("<H", d, pe + 6)[0]; osz = struct.unpack_from("<H", d, pe + 20)[0]; opt = pe + 24
        self.secs = [struct.unpack_from("<IIII", d, opt + osz + i * 40 + 8) for i in range(nsec)]
        clr = self.off(struct.unpack_from("<I", d, opt + 96 + 14 * 8)[0])
        meta = self.off(struct.unpack_from("<I", d, clr + 8)[0])
        vlen = struct.unpack_from("<I", d, meta + 12)[0]; p = meta + 16 + ((vlen + 3) & ~3)
        n = struct.unpack_from("<H", d, p + 2)[0]; p += 4; st = {}
        for _ in range(n):
            o, s = struct.unpack_from("<II", d, p); e = d.index(b"\0", p + 8); st[d[p + 8:e].decode()] = meta + o; p = (e + 4) & ~3
        self.strings, self.us, self.blob = st["#Strings"], st.get("#US"), st["#Blob"]
        t = st.get("#~", st.get("#-")); heap = d[t + 6]; valid = struct.unpack_from("<Q", d, t + 8)[0]
        self.ss = 4 if heap & 1 else 2; self.gs = 4 if heap & 2 else 2; self.bs = 4 if heap & 4 else 2
        cur = t + 24; self.rows = {}
        for i in range(64):
            if valid >> i & 1: self.rows[i] = struct.unpack_from("<I", d, cur)[0]; cur += 4
        self.tables = {}
        for i in range(0x2D):
            if i not in self.rows: continue
            cols = self.cols(SCHEMA[i]); size = sum(c[1] for c in cols)
            self.tables[i] = (cur, size, cols); cur += size * self.rows[i]
    def off(self, rva):
        for vs, va, rs, raw in self.secs:
            if va <= rva < va + max(vs, rs): return rva - va + raw
    def idx(self, t): return 4 if self.rows.get(t, 0) >= 0x10000 else 2
    def cidx(self, name):
        bits, ts = CODED[name]; return 4 if max(self.rows.get(x, 0) for x in ts) >= (1 << (16 - bits)) else 2
    def cols(self, spec):
        out = []
        for c in spec.split():
            if c in ("2", "4"): out.append((c, int(c)))
            elif c == "S": out.append((c, self.ss))
            elif c == "G": out.append((c, self.gs))
            elif c == "B": out.append((c, self.bs))
            elif c.startswith("t:"): out.append((c, self.idx(int(c[2:], 16))))
            else: out.append((c, self.cidx(c[2:])))
        return out
    def row(self, t, i):
        start, size, cols = self.tables[t]; p = start + (i - 1) * size; vals = []
        for kind, sz in cols:
            vals.append(int.from_bytes(self.d[p:p + sz], "little")); p += sz
        return vals
    def s(self, i):
        e = self.d.index(b"\0", self.strings + i); return self.d[self.strings + i:e].decode("utf8", "replace")
    def typedefs(self):
        nest = {}
        for i in range(1, self.rows.get(0x29, 0) + 1):
            c, e = self.row(0x29, i); nest[c] = e
        names = {}
        for i in range(1, self.rows[2] + 1):
            r = self.row(2, i); names[i] = (self.s(r[2]) + "." if r[2] else "") + self.s(r[1])
        full = {}
        for i in names:
            n, j = names[i], i
            while j in nest: j = nest[j]; n = names[j] + "/" + n
            full[i] = n
        return full
    def methods_of(self, ti):
        n = self.rows[2]; r = self.row(2, ti); first = r[5]
        last = self.row(2, ti + 1)[5] if ti < n else self.rows[6] + 1
        return [(m, self.s(self.row(6, m)[3])) for m in range(first, last)]
    def fields_of(self, ti):
        n = self.rows[2]; first = self.row(2, ti)[4]
        last = self.row(2, ti + 1)[4] if ti < n else self.rows[4] + 1
        return [(f, self.s(self.row(4, f)[1])) for f in range(first, last)]
    def trname(self, i):
        r = self.row(1, i); return (self.s(r[2]) + "." if r[2] else "") + self.s(r[1])


# Game reference discovery and extraction
REQUIRED = (
    "mscorlib.dll", "System.dll", "SimIFace.dll", "UI.dll",
    "Sims3GameplaySystems.dll", "Sims3GameplayObjects.dll", "Sims3MetaData.dll",
)
CANONICAL = {name.casefold(): name for name in REQUIRED}
PACKAGES = ("simcore.package", "scripts.package", "gameplay.package")


MANIFEST = "references.json"
CACHE_VERSION = 2


def decode_s3sa(blob):
    if not blob:
        raise ValueError("empty S3SA resource")
    p = 0
    version = blob[p]
    p += 1
    if version < 1 or version > 10:
        raise ValueError("unexpected S3SA version")
    if version > 1:
        n = struct.unpack_from("<i", blob, p)[0]
        if not 0 <= n <= 1024:
            raise ValueError("invalid S3SA game version length")
        p += 4 + n * 2
    p += 4 + 64
    count = struct.unpack_from("<H", blob, p)[0]
    p += 2
    table = blob[p:p + count * 8]
    p += count * 8
    if not table or len(table) != count * 8:
        raise ValueError("invalid S3SA block table")

    seed = sum(struct.unpack_from("<Q", table, i)[0]
               for i in range(0, len(table), 8)) & (len(table) - 1)
    size = len(table)
    output = bytearray()
    plain_table = not any(table)
    for i in range(0, size, 8):
        if table[i] & 1:
            output.extend(bytes(512))
            continue
        if p + 512 > len(blob):
            raise ValueError("truncated S3SA assembly data")
        chunk = blob[p:p + 512]
        p += 512
        if plain_table:
            output.extend(chunk)
            continue
        for v in chunk:
            output.append(v ^ table[seed])
            seed = (seed + v) % size
    return bytes(output)


def installed_game_bin(candidate):
    candidate = Path(candidate).expanduser()
    for folder in (candidate, candidate / "Game" / "Bin", candidate / "Bin",
                   candidate / "The Sims 3" / "Game" / "Bin"):
        if folder.is_dir() and all((folder / name).is_file() for name in PACKAGES):
            return folder
    return None


def windows_registry_paths():
    if os.name != "nt":
        return []
    try:
        import winreg
    except ImportError:
        return []
    found = []
    lookups = [
        (winreg.HKEY_LOCAL_MACHINE, r"SOFTWARE\Sims\The Sims 3", ("Install Dir", "InstallDir")),
        (winreg.HKEY_LOCAL_MACHINE, r"SOFTWARE\Electronic Arts\Sims\The Sims 3", ("Install Dir", "InstallDir")),
        (winreg.HKEY_LOCAL_MACHINE, r"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App 47890", ("InstallLocation",)),
        (winreg.HKEY_CURRENT_USER, r"SOFTWARE\Valve\Steam", ("SteamPath", "SteamExe")),
        (winreg.HKEY_LOCAL_MACHINE, r"SOFTWARE\Valve\Steam", ("InstallPath",)),
    ]
    for hive, key, names in lookups:
        for view in (0, winreg.KEY_WOW64_32KEY, winreg.KEY_WOW64_64KEY):
            try:
                with winreg.OpenKey(hive, key, 0, winreg.KEY_READ | view) as handle:
                    for name in names:
                        try:
                            found.append(str(winreg.QueryValueEx(handle, name)[0]))
                        except OSError:
                            continue
            except OSError:
                continue
    return found


def steam_libraries(steam_root):
    steam_root = Path(steam_root)
    if steam_root.name.casefold() == "steam.exe":
        steam_root = steam_root.parent
    yield steam_root
    vdf = steam_root / "steamapps" / "libraryfolders.vdf"
    if vdf.is_file():
        try:
            data = vdf.read_text(encoding="utf-8-sig", errors="replace")
            for found in re.findall(r'"path"\s+"([^"]+)"', data, flags=re.I):
                yield Path(found.replace("\\\\", "\\"))
            for found in re.findall(r'^\s*"\d+"\s+"([^"]+)"', data, flags=re.M):
                yield Path(found.replace("\\\\", "\\"))
        except OSError:
            pass


def install_candidates(explicit=None):
    seen = set()

    def add(path):
        if not path:
            return
        name = str(path).strip().strip('"')
        if not name:
            return
        key = os.path.normcase(os.path.normpath(name))
        if key not in seen:
            seen.add(key)
            yield Path(name)

    if explicit:
        yield from add(explicit)
        return
    for env_name in ("SIMS3_GAME_DIR", "SIMS3_INSTALL_DIR"):
        yield from add(os.getenv(env_name))
    registry = windows_registry_paths()
    for path in registry:
        yield from add(path)

    roots = [os.getenv("ProgramFiles(x86)"), os.getenv("ProgramFiles"),
             os.getenv("PROGRAMW6432")]
    for root in roots:
        if not root:
            continue
        for segment in ("EA Games", "Origin Games", "Electronic Arts", "Steam"):
            yield from add(Path(root) / segment / "The Sims 3")

    steam_roots = []
    for item in registry:
        if "steam" in item.lower():
            steam_roots.append(item)
    for root in roots:
        if root:
            steam_roots.append(str(Path(root) / "Steam"))
    if os.name == "nt":
        for drive in "CDEFGHIJKLMNOPQRSTUVWXYZ":
            if not Path(drive + ":\\").exists():
                continue
            steam_roots.extend([drive + ":\\Steam", drive + ":\\SteamLibrary",
                                drive + ":\\Games\\Steam", drive + ":\\Games\\SteamLibrary"])
            for base in ("EA Games", "Origin Games", "Electronic Arts", "Games"):
                yield from add(Path(drive + ":\\") / base / "The Sims 3")

    for root in steam_roots:
        for library in steam_libraries(root):
            yield from add(library / "steamapps" / "common" / "The Sims 3")


def validated_references(folder):
    paths, hashes = {}, {}
    if folder.is_dir():
        for path in folder.iterdir():
            name = CANONICAL.get(path.name.casefold())
            if name and path.is_file():
                if name in paths:
                    raise ValueError(f"{folder}: more than one copy of {name}")
                paths[name] = path
    missing = [name for name in REQUIRED if name not in paths]
    if missing:
        raise ValueError(f"{folder}: missing " + ", ".join(missing))
    for name in REQUIRED:
        path = paths[name]
        data = path.read_bytes()
        try:
            if module_name(data).casefold() != name.casefold():
                raise ValueError(f"expected module {name}")
            if name == "UI.dll":
                require_ui_contract(read_types(data))
            elif name == "Sims3GameplaySystems.dll":
                gameplay_types = read_types(data)
                require_genie_contract(gameplay_types)
                require_witch_contract(gameplay_types)
            elif name == "Sims3GameplayObjects.dll":
                require_station_contract(read_types(data))
        except (ValueError, IndexError, KeyError, struct.error) as error:
            raise ValueError(f"{path}: {error}") from error
        hashes[name] = hashlib.sha256(data).hexdigest()
    return paths, hashes


def source_stamp(bin_dir):
    packages = {}
    for name in PACKAGES:
        stat = (bin_dir / name).stat()
        packages[name] = [stat.st_size, stat.st_mtime_ns]
    return {"directory": str(bin_dir), "packages": packages}


def load_manifest(output):
    path = output / MANIFEST
    if not path.is_file():
        return None
    try:
        data = json.loads(path.read_text(encoding="utf-8"))
        if not isinstance(data, dict) or data.get("version") != CACHE_VERSION:
            raise ValueError("unknown reference cache version")
        if not isinstance(data.get("source"), dict) or not isinstance(data.get("sha256"), dict):
            raise ValueError("incomplete reference cache record")
        return data
    except (OSError, ValueError) as error:
        print(f"Reference cache record needs refreshing: {error}", flush=True)
        return None


def extract(bin_dir, staging):
    missing = set(REQUIRED)
    for package_name in PACKAGES:
        package = bin_dir / package_name
        for entry in index(package):
            if entry.key.type != S3SA:
                continue
            try:
                data = decode_s3sa(read(package, entry))
                name = CANONICAL.get(module_name(data).casefold())
            except (ValueError, KeyError, IndexError, struct.error) as error:
                print(f"    skipped unreadable script {entry.key}: {error}", flush=True)
                continue
            if name in missing:
                (staging / name).write_bytes(data)
                missing.remove(name)
                if not missing:
                    return
    raise ValueError("missing game package resources for " + ", ".join(sorted(missing)))


def extract_reference_set(bin_dir, output, stamp):
    target = output.resolve()
    game_root = bin_dir.parent.parent if bin_dir.parent.name.casefold() == "game" else bin_dir
    if target == game_root or game_root in target.parents:
        raise ValueError("the dependency cache must be outside the game installation")
    output.parent.mkdir(parents=True, exist_ok=True)
    with TemporaryDirectory(prefix="sims3-refs-", dir=output.parent) as temporary:
        staging = Path(temporary)
        extract(bin_dir, staging)
        _, hashes = validated_references(staging)
        if source_stamp(bin_dir) != stamp:
            raise ValueError("game packages changed during extraction")
        manifest = {"version": CACHE_VERSION, "source": stamp, "sha256": hashes}
        (staging / MANIFEST).write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
        output.mkdir(exist_ok=True)
        for name in REQUIRED:
            (staging / name).replace(output / name)
        (staging / MANIFEST).replace(output / MANIFEST)
    return {name: output / name for name in REQUIRED}, hashes


def prepare_references(project, game_dir=None, refresh=False):
    output = project.resolve() / ".deps" / "Sims3"
    manifest = load_manifest(output)
    cached = None
    cache_error = None
    try:
        cached = validated_references(output)
    except (OSError, ValueError) as error:
        cache_error = error
        if output.exists():
            print(f"Reference cache needs refreshing: {error}", flush=True)

    override = game_dir or os.getenv("SIMS3_GAME_DIR") or os.getenv("SIMS3_INSTALL_DIR")
    candidates = install_candidates(override)
    if not override and manifest and isinstance(manifest["source"].get("directory"), str):
        recorded = Path(manifest["source"]["directory"])
        candidates = chain((recorded,), candidates)

    checked = set()
    last_error = None
    for candidate in candidates:
        bin_dir = installed_game_bin(candidate)
        if bin_dir is None:
            continue
        bin_dir = bin_dir.resolve()
        if bin_dir in checked:
            continue
        checked.add(bin_dir)
        try:
            stamp = source_stamp(bin_dir)
            if (not refresh and cached and manifest
                    and stamp == manifest["source"] and cached[1] == manifest["sha256"]):
                return cached
            print("Extracting Sims 3 references from:", bin_dir, flush=True)
            return extract_reference_set(bin_dir, output, stamp)
        except (OSError, ValueError, struct.error) as error:
            last_error = error
            print(f"  Dependency extraction failed for {bin_dir}: {error}", flush=True)

    if not checked and not override and not refresh and cached:
        if (not (output / MANIFEST).exists()
                or (manifest and cached[1] == manifest["sha256"])):
            print("Reusing compatible cached references. No installed game packages were found.", flush=True)
            return cached
        cache_error = ValueError("the cached DLLs no longer match their extraction record")
    detail = last_error or cache_error
    message = ("Could not prepare a complete original Sims 3 reference set. "
               "Set SIMS3_GAME_DIR to the base-game folder or its Game\\Bin directory.")
    if detail:
        message += "\n" + str(detail)
    raise ValueError(message)


# Native Fairy needs contract
def validate_fairy_native_contract(paths):
    ui=Module(paths['UI.dll']); game=Module(paths['Sims3GameplaySystems.dll'])
    contracts=[(ui,'Sims3.UI.Hud.MotivesPanel',('get_Instance',),('mHungerPlantSimWraps','mBladderPlantSimWraps','mMotiveBars')),
               (ui,'Sims3.UI.Hud.MotivesPanel/MotiveBar',(),('mForegroundFillWin',)),
               (game,'Sims3.Gameplay.Autonomy.Motive',('DisableMotive','EnableMotive'),('mInstanceDisabled','mInstanceHasDecay'))]
    for module,name,methods,fields in contracts:
        ids={n:i for i,n in module.typedefs().items()}
        if name not in ids: raise ValueError('Missing native Fairy UI type: '+name)
        ti=ids[name]; found_methods={n for _,n in module.methods_of(ti)}; found_fields={n for _,n in module.fields_of(ti)}
        if not set(methods)<=found_methods or not set(fields)<=found_fields:
            raise ValueError('Native Fairy need-cover contract changed: '+name)
