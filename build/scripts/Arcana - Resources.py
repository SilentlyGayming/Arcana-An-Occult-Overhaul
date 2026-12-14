"""Arcana build: resources responsibilities."""
import re
from pathlib import Path
from arcana_packaging import fnv64
import struct

# Shared C# source inspection. The catalog declarations must retain literal
# Power(...) calls and IDs; this is a C# 3 lexical scanner, not a C# compiler.
# Build scripts run in a fresh process. Index each project once per invocation.
_SOURCE_INDEX = {}
_TYPE = re.compile(
    r'^[ \t]*(?:(?:internal|public|private|protected|static|sealed|abstract|partial|new)\s+)*'
    r'(?:class|struct|interface|enum)\s+(?P<name>[A-Za-z_]\w*)\b', re.M)
# Match complete comments, normal/character literals and verbatim strings in
# source order; replacing them with spaces preserves offsets and line boundaries.
_NONCODE = re.compile(r'//[^\n]*|/\*.*?\*/|@"(?:""|[^"])*"|"(?:\\.|[^"\\\r\n])*"|\'(?:\\.|[^\'\\\r\n])*\'', re.S)


def _mask(text):
    return _NONCODE.sub(lambda m: re.sub(r'[^\r\n]', ' ', m.group()), text)


def _source_index(root_dir):
    root = Path(root_dir).resolve()
    if root not in _SOURCE_INDEX:
        definitions = {}
        for path in sorted((root / 'src').rglob('*.cs')):
            text = path.read_text(encoding='utf-8-sig')
            masked = _mask(text)
            for match in _TYPE.finditer(masked):
                definitions.setdefault(match.group('name'), []).append((path, text, masked, match))
        _SOURCE_INDEX[root] = definitions
    return _SOURCE_INDEX[root]


def _definition(root_dir, name):
    matches = _source_index(root_dir).get(name, [])
    if not matches:
        raise KeyError(name)
    if len(matches) != 1:
        raise ValueError(f"Ambiguous C# type {name}: " + ', '.join(str(item[0]) for item in matches))
    return matches[0]


def file_text(root_dir, name):
    return _definition(root_dir, name)[1]


def class_text(root_dir, name):
    path, text, masked, match = _definition(root_dir, name)
    start = masked.find('{', match.end())
    if start < 0:
        raise ValueError(f"{path}: missing body for {name}")
    depth = 0
    for index in range(start, len(masked)):
        if masked[index] == '{':
            depth += 1
        elif masked[index] == '}':
            depth -= 1
            if depth == 0:
                return text[match.start():index + 1]
    raise ValueError(f"{path}: unclosed body for {name}")


# Perk tree metadata
ROOT = Path(__file__).resolve().parents[2]
IMAGE = 0x2F7D0004
PNG_SIGNATURE = b"\x89PNG\r\n\x1a\n"


class Tree:
    def __init__(self, source, icons, prefix, id_base, text_prefix, occult, paths=0, blanks=0, ultimate=False):
        self.source, self.icons, self.prefix = source, icons, prefix
        self.id_base, self.text_prefix, self.occult = id_base, text_prefix, occult
        self.paths, self.blanks, self.ultimate = paths, blanks, ultimate

    def catalog(self):
        if self.source is None:
            return []
        text = class_text(ROOT, self.source)
        return re.findall(r'(?<![A-Za-z])Power\("(\w+)"', text)

    def instance(self, perk):
        return fnv64(self.prefix + perk)

    def id(self, kind, index):
        return self.id_base + kind * 0x100 + index

    def icon_path(self, perk):
        return self.icons / (perk + ".png")


WITCH = Tree("WitchTree", ROOT / "assets" / "UI" / "Icons" / "Occult" / "Witch" / "Powers", "SupernaturalExpanded.WitchIcon.",
             0x53E12000, "Arcana.Witch.Perk.", "Witch")
GENIE = Tree("GenieTree", ROOT / "assets" / "UI" / "Icons" / "Occult" / "Genie" / "Powers", "SupernaturalExpanded.GenieIcon.",
             0x53E14000, "Arcana.Genie.Perk.", "Genie", paths=2, ultimate=True)
FAIRY = Tree("FairyTree", ROOT / "assets" / "UI" / "Icons" / "Occult" / "Fairy" / "Powers", "SupernaturalExpanded.FairyIcon.", 0x53E16000, "Arcana.Fairy.Perk.", "Fairy", paths=4, ultimate=True)
TREES = (WITCH, GENIE, FAIRY)
PAGES = TREES


def icons(tree=WITCH):
    found = {}
    for index, perk in enumerate(tree.catalog()):
        path = tree.icon_path(perk)
        if path.is_file():
            data = path.read_bytes()
            if data[:8] != PNG_SIGNATURE:
                raise ValueError(f"{path} is not a PNG file")
            found[index] = (perk, tree.instance(perk), data)
    return found


# Vampire textures and thumbnails
IMG=0x00B2D882
THUMB=0x626F60CE
THUMB_INSTANCE=0x08146A9FB7FA3A0A
THUMB_GROUPS=(1, 2, 3, 4)
REPLACE={
  (IMG, 0, 0x9C4DC2ABCC9D8BFE): 'BiteMark_Multiplier.dds',
  (IMG, 0, 0x9C4DC2ABCC9D8BE0): 'BiteMark_Specular.dds',
}

DEFAULT_ASSETS = (Path(__file__).resolve().parents[2] / "assets" / "Textures"
                  / "Vampires" / "BiteMark")
DEFAULT_THUMBNAILS = (Path(__file__).resolve().parents[2] / "assets" / "Thumbnails"
                      / "Vampires" / "BiteMark")


def check_dds(blob: bytes, fmt: bytes, name: str):
    if len(blob)<128 or blob[:4]!=b'DDS ':
        raise ValueError(f'{name}: not a DDS')
    w=struct.unpack_from('<I',blob,16)[0]
    h=struct.unpack_from('<I',blob,12)[0]
    mip=struct.unpack_from('<I',blob,28)[0]
    fourcc=blob[84:88]
    if (w,h,mip,fourcc)!=(1024,1024,11,fmt):
        raise ValueError(f'{name}: expected 1024x1024, 11 mips, {fmt!r}; got {w}x{h}, {mip} mips, {fourcc!r}')
    if len(blob)!=(1398256 if fmt==b'DXT5' else 699192):
        raise ValueError(f'{name}: unexpected DDS length {len(blob)}')


def replacement_payloads(assets: Path = None):
    directory = Path(assets) if assets is not None else DEFAULT_ASSETS
    resources = []
    for (typ, group, instance), filename in REPLACE.items():
        path = directory / filename
        if not path.is_file():
            raise FileNotFoundError(
                f"Vampire bite-mark texture not found: {path}\n"
                "Keep both DDS files in assets/Textures/Vampires/BiteMark/."
            )
        data = path.read_bytes()
        check_dds(data, b'DXT5' if 'Multiplier' in filename else b'DXT1', filename)
        resources.append((typ, group, instance, data))
    return resources


def thumbnail_payloads(assets: Path = None):
    directory=Path(assets) if assets is not None else DEFAULT_THUMBNAILS
    resources=[]
    for group in THUMB_GROUPS:
        filename=f'VampireBirthMark_256_Group_{group:08X}.png'
        path=directory / filename
        if not path.is_file():
            raise FileNotFoundError(
                f"Vampire birth-mark CAS thumbnail not found: {path}\n"
                "Keep all four PNGs in assets/Thumbnails/Vampires/BiteMark/."
            )
        data=path.read_bytes()
        if (len(data) < 33 or data[:8] != b'\x89PNG\r\n\x1a\n'
                or data[12:16] != b'IHDR'
                or struct.unpack_from('>II', data, 16) != (256,256)):
            raise ValueError(f'{filename}: expected an unmodified 256x256 PNG')
        resources.append((THUMB, group, THUMB_INSTANCE, data))
    return resources
