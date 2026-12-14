"""Arcana build: ui responsibilities."""
from pathlib import Path
import struct
import zlib
from arcana_packaging import Key, fnv64
import math
import re
import xml.etree.ElementTree as ET
from arcana_resources import file_text
from arcana_resources import ROOT as PROJECT, PAGES, icons

# Action menu icons
ASSET_ROOT = Path(__file__).resolve().parents[2]
ACTION_SPECIES = ('Witch', 'Fairy', 'Genie')
SIZE = 32

def action_key(species):
    return Key(0x2F7D0004, 0, fnv64('SupernaturalExpanded.ActionIcon.' + species))

def action_resources():
    result = []
    for species in ACTION_SPECIES:
        path = ASSET_ROOT / 'assets/UI/Icons/Occult' / species / 'Menu' / (species + 'Menu.png')
        data = path.read_bytes()
        if data[:8] != b'\x89PNG\r\n\x1a\n' or struct.unpack_from('>IIBB', data, 16) != (SIZE, SIZE, 8, 6):
            raise ValueError('Action icon must be a 32px RGBA PNG: ' + species)
        position = 8
        compressed = bytearray()
        while position < len(data):
            length = struct.unpack_from('>I', data, position)[0]
            block = data[position+4:position+8+length]
            if zlib.crc32(block) & 0xffffffff != struct.unpack_from('>I', data, position+8+length)[0]:
                raise ValueError('Action icon CRC mismatch: ' + species)
            if block[:4] == b'IDAT': compressed.extend(block[4:])
            position += length + 12
        if position != len(data) or len(zlib.decompress(compressed)) != SIZE * (1 + SIZE * 4):
            raise ValueError('Action icon pixel data invalid: ' + species)
        result.append((action_key(species), data))
    # Intentional EA FairyHiddenTrait icon overrides, verified in EP7 FullBuild_p15.
    # Keep custom keys as well, for Arcana's explicit menu/queue icons.
    fairy_menu = ASSET_ROOT / 'assets/UI/Icons/Occult/Fairy/Menu/FairyMenu.png'
    fairy_large = ASSET_ROOT / 'assets/UI/Icons/Occult/Fairy/Lifestate/FairyLifestate.png'
    for name, path in (('trait_Fairy_s', fairy_menu), ('trait_Fairy', fairy_large)):
        data = path.read_bytes()
        if not data.startswith(b'\x89PNG\r\n\x1a\n'):
            raise ValueError('Invalid Fairy trait replacement: ' + str(path))
        result.append((Key(0x2F7D0004, 0x70000000, fnv64(name)), data))
    return result


# HUD and life state icons
NAMES = ('Fairy', 'Ghost', 'Genie', 'Mermaid', 'Vampire', 'Werewolf')
STATUS_SPECIES = ('Witch', 'Fairy', 'Vampire', 'Werewolf', 'Genie', 'Mermaid')
STATUS_ICONS = tuple((species, kind) for species in STATUS_SPECIES for kind in ('Skill', 'Power'))
STATUS_NAMES = tuple(species + kind for species, kind in STATUS_ICONS)
OCCULT_ICONS = ASSET_ROOT / 'assets' / 'UI' / 'Icons' / 'Occult'
HUD_FILES = {name: ('Vampire.png' if name == 'Vampire' else name + 'HUD.png') for name in NAMES}
PALETTE = (
    ('Witch',    0xFF4D63D3),
    ('Fairy',    0xFF25D7A6),
    ('Vampire',  0xFF6629C6),
    ('Werewolf', 0xFFEC2233),
    ('Genie',    0xFFF9AD00),
    ('Mermaid',  0xFF0098DF),
    ('Ghost',    0xFF2CE0ED),
)

BAR_TRACK = 0xFF263158
BAR_SATURATION = 0.70
BAR_HUE = {'Witch': 250.0}
BAR_KEEP_DISTANCE = 60.0
BAR_TEXTURE = 0.97


def _lab(rgb):
    def linear(value):
        value /= 255.0
        return ((value + 0.055) / 1.055) ** 2.4 if value > 0.04045 else value / 12.92
    r, g, b = (linear(v) for v in rgb)
    x = (0.4124 * r + 0.3576 * g + 0.1805 * b) / 0.95047
    y = 0.2126 * r + 0.7152 * g + 0.0722 * b
    z = (0.0193 * r + 0.1192 * g + 0.9505 * b) / 1.08883
    def curve(t):
        return t ** (1 / 3.0) if t > 0.008856 else 7.787 * t + 16 / 116.0
    fx, fy, fz = curve(x), curve(y), curve(z)
    return (116 * fy - 16, 500 * (fx - fy), 200 * (fy - fz))


def _rgb(color):
    return ((color >> 16) & 255, (color >> 8) & 255, color & 255)


def bar_distance(tint):
    a = _lab(tuple(round(v * BAR_TEXTURE) for v in _rgb(tint)))
    b = _lab(tuple(round(v * BAR_TEXTURE) for v in _rgb(BAR_TRACK)))
    return sum((p - q) ** 2 for p, q in zip(a, b)) ** 0.5


def bar_tint(name, accent):
    import colorsys
    if name not in BAR_HUE and bar_distance(accent) >= BAR_KEEP_DISTANCE:
        return accent
    hue, saturation, _ = colorsys.rgb_to_hsv(*(v / 255.0 for v in _rgb(accent)))
    hue = BAR_HUE[name] / 360.0 if name in BAR_HUE else hue
    red, green, blue = colorsys.hsv_to_rgb(hue, max(saturation, BAR_SATURATION), 1.0)
    return 0xFF000000 | (round(red * 255) << 16) | (round(green * 255) << 8) | round(blue * 255)


BAR_TINTS = tuple((name, bar_tint(name, color)) for name, color in PALETTE)

IMAGE = 0x2F7D0004
LIFE_ART_SIZE = 128
LIFE_ART = tuple((name, OCCULT_ICONS / name / 'Lifestate' / (name + 'Lifestate.png')) for name, _ in PALETTE)
GENERATED = ASSET_ROOT / 'build' / 'output' / 'generated' / 'OccultAssetData.g.cs'


def hud_key(name):
    return Key(IMAGE, 0, fnv64('SupernaturalExpanded.HudIcon.' + name))


def status_key(name):
    return Key(IMAGE, 0, fnv64('SupernaturalExpanded.StatusIcon.' + name))


def life_art_key(species):
    return Key(IMAGE, 0, fnv64('SupernaturalExpanded.LifeStateArt.' + species))


def validate_life_art(data, species):
    if data[:8] != b'\x89PNG\r\n\x1a\n' or data[12:16] != b'IHDR':
        raise ValueError('Life State art is not a PNG: ' + species)
    width, height, depth, color = struct.unpack_from('>IIBB', data, 16)
    if (width, height, depth, color) != (LIFE_ART_SIZE, LIFE_ART_SIZE, 8, 6):
        raise ValueError('Life State art must be the original %dx%d 8-bit RGBA PNG: %s' % (LIFE_ART_SIZE, LIFE_ART_SIZE, species))
    if zlib.crc32(data[12:29]) & 0xffffffff != struct.unpack_from('>I', data, 29)[0]:
        raise ValueError('Life State art IHDR CRC mismatch: ' + species)


def present_life_art():
    return [species for species, path in LIFE_ART if path.is_file()]

def validate_png(data):
    if data[:8] != b'\x89PNG\r\n\x1a\n':
        raise ValueError('HUD icon is not PNG')
    offset, chunks, compressed = 8, [], bytearray()
    interlace = 0
    while offset < len(data):
        size, = struct.unpack_from('>I', data, offset)
        kind = data[offset + 4:offset + 8]
        body = data[offset + 8:offset + 8 + size]
        crc, = struct.unpack_from('>I', data, offset + 8 + size)
        if zlib.crc32(kind + body) & 0xffffffff != crc:
            raise ValueError('HUD PNG CRC mismatch')
        chunks.append(kind)
        if kind == b'IHDR':
            width, height, depth, color, compression, filtering, interlace = struct.unpack('>IIBBBBB', body)
            if (width, height, depth, color, compression, filtering) != (24, 16, 8, 6, 0, 0) or interlace not in (0, 1):
                raise ValueError('HUD icons must be 24x16 8-bit RGBA PNGs')
        if kind == b'IDAT':
            compressed.extend(body)
        offset += size + 12
    if offset != len(data) or chunks[0] != b'IHDR' or chunks[-1] != b'IEND' or chunks.count(b'IHDR') != 1:
        raise ValueError('Invalid HUD PNG structure')
    pixels = zlib.decompress(compressed)
    passes = ((0, 0, 1, 1),) if interlace == 0 else ((0, 0, 8, 8), (4, 0, 8, 8), (0, 4, 4, 8), (2, 0, 4, 4), (0, 2, 2, 4), (1, 0, 2, 2), (0, 1, 1, 2))
    cursor = 0
    for x, y, dx, dy in passes:
        columns = len(range(x, 24, dx))
        if not columns:
            continue
        for _ in range(y, 16, dy):
            if cursor >= len(pixels) or pixels[cursor] > 4:
                raise ValueError('Invalid HUD PNG scanline')
            cursor += 1 + columns * 4
    if cursor != len(pixels):
        raise ValueError('Invalid HUD PNG pixel data length')


def hud_resources():
    result = []
    for name in NAMES:
        data = (OCCULT_ICONS / name / 'HUD' / HUD_FILES[name]).read_bytes()
        validate_png(data)
        result.append((hud_key(name), data))
    if len({k for k, _ in result}) != len(NAMES):
        raise ValueError('HUD icon key collision')
    return result


def status_resources():
    result = []
    for species, kind in STATUS_ICONS:
        name = species + kind
        data = (OCCULT_ICONS / species / 'Skills' / (name + '.png')).read_bytes()
        if data[:8] != b'\x89PNG\r\n\x1a\n':
            raise ValueError('Status icon is not PNG: ' + name)
        result.append((status_key(name), data))
    if len({key for key, _ in result}) != len(STATUS_NAMES):
        raise ValueError('Status icon key collision')
    return result

def life_state_resources():
    result = []
    for species, path in LIFE_ART:
        if path.is_file():
            data = path.read_bytes()
            validate_life_art(data, species)
            result.append((life_art_key(species), data))
    return result


def source():
    rows = [

        'using System;',
        'using Sims3.SimIFace;',
        'using Sims3.UI.Hud;',
        '',
        'namespace Arcana',
        '{',
        '    internal static class OccultAssetData',
        '    {',
        '        internal const OccultTypes SupportedTypes =',
        '            ' + ' | '.join('OccultTypes.' + name for name, _ in PALETTE) + ';',
        '',
        '        private static readonly OccultTypes[] Order =',
        '        {',
        '            ' + ', '.join('OccultTypes.'+name for name, _ in PALETTE),
        '        };',
        '',
        '        private static readonly uint[] Accents =',
        '        {',
        '            ' + ', '.join('0x%08X' % color for _, color in PALETTE),
        '        };',
        '',

        '        private static readonly uint[] BarTints =',
        '        {',
        '            ' + ', '.join('0x%08X' % color for _, color in BAR_TINTS),
        '        };',
        '',
        '        internal static OccultTypes Primary(OccultTypes types)',
        '        {',
        '            foreach (OccultTypes type in Order)',
        '            {',
        '                if ((types & type) != OccultTypes.None)',
        '                {',
        '                    return type;',
        '                }',
        '            }',
        '            return OccultTypes.None;',
        '        }',
        '',
        '        internal static uint Accent(OccultTypes primary)',
        '        {',
        '            int index = Array.IndexOf(Order, primary);',
        '            return index < 0 ? 0u : Accents[index];',
        '        }',
        '',
        '        internal static uint BarTint(OccultTypes primary)',
        '        {',
        '            int index = Array.IndexOf(Order, primary);',
        '            return index < 0 ? 0u : BarTints[index];',
        '        }',
        '',
    ]
    for name in NAMES:
        rows.append('        internal const ulong %s = 0x%016Xul;' % (name, hud_key(name).instance))
    for name in STATUS_NAMES:
        rows.append('        internal const ulong %sStatus = 0x%016Xul;' % (name, status_key(name).instance))
    for species in ACTION_SPECIES:
        rows.append('        internal const ulong %sActionIcon = 0x%016Xul;' % (species, action_key(species).instance))
    present = present_life_art()
    for species in present:
        rows.append('        internal const ulong %sLifeStateArt = 0x%016Xul;' % (species, life_art_key(species).instance))
    rows += [
        '',

        '        internal static ulong LifeStateArt(OccultTypes type)',
        '        {',
    ]
    if present:
        rows.append('            switch (type)')
        rows.append('            {')
        for species in present:
            rows.append('                case OccultTypes.%s: return %sLifeStateArt;' % (species, species))
        rows.append('                default: return 0ul;')
        rows.append('            }')
    else:
        rows.append('            return 0ul;')
    rows += [
        '        }',
        '',
        '        internal static ulong StatusIcon(OccultTypes type, bool power)',
        '        {',
        '            switch (type)',
        '            {',
    ]
    for species in STATUS_SPECIES:
        rows.append('                case OccultTypes.%s: return power ? %sPowerStatus : %sSkillStatus;' % (species, species, species))
    rows += [
        '                default: return 0ul;',
        '            }',
        '        }',
        '',
        '        internal static bool TryGetIcon(OccultTypes type, out ResourceKey key)',
        '        {',
        '            switch (type)',
        '            {',
    ]
    for name in NAMES:
        rows.append('                case OccultTypes.%s: key = new ResourceKey(%s, 0x2F7D0004, 0); return true;' % (name, name))
    rows += [
        '                default: key = default(ResourceKey); return false;',
        '            }',
        '        }',
        '    }',
        '}',
        '',
    ]
    return '\n'.join(rows)


def generate_hud_keys(destination=GENERATED):
    hud_resources()
    status_resources()
    life_state_resources()
    for species, path in LIFE_ART:
        if not path.is_file():
            print('NOTE: %s Life State art not found (%s); the Journal keeps its small icon.' % (species, path.relative_to(ASSET_ROOT)))
    if len({name for name, _ in PALETTE}) != len(PALETTE) or len(PALETTE) != 7:
        raise ValueError('Duplicate or missing palette entries')
    destination.parent.mkdir(parents=True, exist_ok=True)
    destination.write_bytes(source().encode('utf-8'))


# Generated interface artwork
PNG_SIGNATURE = b"\x89PNG\r\n\x1a\n"


def rgba_png(width, height, pixel_at):
    def chunk(kind, data):
        crc = zlib.crc32(kind + data) & 0xffffffff
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", crc)

    rows = bytearray()
    for y in range(height):
        rows.append(0)
        for x in range(width):
            rows.extend(pixel_at(x, y))
    header = struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header) + chunk(b"IDAT", zlib.compress(rows, 9)) + chunk(b"IEND", b"")


HALO_FACE_WIDTH = 29
HALO_FACE_HEIGHT = 24
HALO_PAD = 1.6
HALO_DENSITY = 4
HALO_WIDTH = math.ceil((HALO_FACE_WIDTH + 2 * HALO_PAD) * HALO_DENSITY)
HALO_HEIGHT = math.ceil((HALO_FACE_HEIGHT + 2 * HALO_PAD) * HALO_DENSITY)
HALO_INSTANCE = fnv64("SupernaturalExpanded.UI.PerkHalo.r75")


def halo_pixel(x, y):
    radius = 4.0
    dx = abs((x + .5) / HALO_WIDTH - .5) * (HALO_FACE_WIDTH + 2 * HALO_PAD) - HALO_FACE_WIDTH / 2 + radius
    dy = abs((y + .5) / HALO_HEIGHT - .5) * (HALO_FACE_HEIGHT + 2 * HALO_PAD) - HALO_FACE_HEIGHT / 2 + radius
    distance = math.hypot(max(0, dx), max(0, dy)) + min(max(dx, dy), 0) - radius
    if distance < -.75 or distance >= HALO_PAD:
        return (255, 211, 95, 0)
    core = math.exp(-.5 * (distance / .36)**2)
    haze = 1 - max(0, distance) / HALO_PAD
    alpha = max(0, min(1, (distance + .75) / .4)) * (.74 * core + .23 * haze * haze)
    return (255, round(193 + 42 * core), round(61 + 85 * core), round(255 * alpha))


def halo_resources():
    return [(HALO_INSTANCE, rgba_png(HALO_WIDTH, HALO_HEIGHT, halo_pixel))]


STAR_INSTANCE = fnv64("SupernaturalExpanded.UI.PerkSelectionStarSpin.r75")
STAR_FRAMES = 12
STAR_SIZE = 32


def star_png(frame):
    rotation = -math.pi / 2 + math.tau * frame / (5 * STAR_FRAMES)
    center = STAR_SIZE / 2
    points = []
    for i in range(10):
        angle = rotation + i * math.pi / 5
        radius = STAR_SIZE * (0.47 if i % 2 == 0 else 0.23)
        points.append((center + radius * math.cos(angle), center + radius * math.sin(angle)))
    edges = list(zip(points, points[1:] + points[:1]))

    def inside(x, y):
        return sum((y1 > y) != (y2 > y) and x < x1 + (x2 - x1) * (y - y1) / (y2 - y1)
                   for (x1, y1), (x2, y2) in edges) % 2

    def pixel(x, y):
        coverage = sum(inside(x + ox, y + oy) for ox in (.25, .75) for oy in (.25, .75))
        return (255, 255, 255, round(255 * coverage / 4))

    return rgba_png(STAR_SIZE, STAR_SIZE, pixel)


def star_resources():
    return [(STAR_INSTANCE + frame, star_png(frame)) for frame in range(STAR_FRAMES)]


GLITTER_BODY_INSTANCE = fnv64("SupernaturalExpanded.UI.RankGlitter.Body.r75")
GLITTER_TIP_INSTANCE = fnv64("SupernaturalExpanded.UI.RankGlitter.Tip.r75")
GLITTER_WIDTH, GLITTER_PERIOD = 36, 180
GLITTER_STARS = ((.31, 3, 1.1), (.66, 19, .7), (.43, 33, .7), (.55, 48, 1.25),
                 (.76, 63, .65), (.27, 74, .75), (.48, 89, 1.15), (.69, 100, .65),
                 (.34, 114, .8), (.54, 125, 1.05), (.77, 141, .7), (.24, 153, .7),
                 (.41, 165, 1.1), (.63, 175, .7))


def glitter_body(x, y):
    y = (y + .5) % GLITTER_PERIOD
    u = (x + .5) / GLITTER_WIDTH
    edge = math.sin(math.pi * u) ** 1.6
    ribbon = math.sin(math.tau * (y / GLITTER_PERIOD + u * .38))
    shine = (.19 + .08 * ribbon) * edge
    sparkle = 0
    for sx, sy, scale in GLITTER_STARS:
        dx = abs(u - sx) * GLITTER_WIDTH
        dy = min(abs(y - sy), GLITTER_PERIOD - abs(y - sy))
        core = math.exp(-.5 * ((dx / (1.6 * scale))**2 + (dy / (2.6 * scale))**2))
        arms = math.exp(-.5 * ((dx / (.7 * scale))**2 + (dy / (5.1 * scale))**2))
        sparkle = max(sparkle, .72 * core + .28 * arms)
    return (round(145 + 94 * sparkle), round(142 + 103 * sparkle), 255,
            round(255 * min(.95, shine + .74 * sparkle)))


def glitter_tip(x, y):
    dx, dy = abs((x + .5) / GLITTER_WIDTH - .5), abs((y + .5) / GLITTER_WIDTH - .5)
    core = math.exp(-.5 * ((dx / .085)**2 + (dy / .075)**2))
    rays = max(math.exp(-.5 * ((dx / .036)**2 + (dy / .23)**2)),
               math.exp(-.5 * ((dx / .24)**2 + (dy / .032)**2)))
    mask = max(0, 1 - 2 * max(dx, dy))
    return (round(181 + 74 * core), round(181 + 74 * core), 255,
            round(255 * min(1, .4 * rays + .82 * core) * mask))


def glitter_resources():
    return [(GLITTER_BODY_INSTANCE, rgba_png(GLITTER_WIDTH, GLITTER_PERIOD, glitter_body)),
            (GLITTER_TIP_INSTANCE, rgba_png(GLITTER_WIDTH, GLITTER_WIDTH, glitter_tip))]


MASK_SOURCE = "stock"
MASK_STOCK_KEY = "69e704d5dd095e39"
MASK_SIZE = 64
MASK_RADIUS = 8
MASK_CUSTOM_NAME = "SupernaturalExpanded.UI.PortraitMask"
_MASK_SAMPLES = 8


def portrait_mask_key():
    return MASK_STOCK_KEY if MASK_SOURCE == "stock" else f"{fnv64(MASK_CUSTOM_NAME):016x}"


def _mask_coverage(x, y):
    inside = 0
    for sy in range(_MASK_SAMPLES):
        for sx in range(_MASK_SAMPLES):
            px = x + (sx + 0.5) / _MASK_SAMPLES
            py = y + (sy + 0.5) / _MASK_SAMPLES
            cx = min(max(px, MASK_RADIUS), MASK_SIZE - MASK_RADIUS)
            cy = min(max(py, MASK_RADIUS), MASK_SIZE - MASK_RADIUS)
            if (px - cx) ** 2 + (py - cy) ** 2 <= MASK_RADIUS ** 2:
                inside += 1
    return inside / (_MASK_SAMPLES * _MASK_SAMPLES)


def portrait_mask_png():
    def pixel(x, y):
        alpha = round(255 * _mask_coverage(x, y))
        value = 255 if alpha else 0
        return (value, value, value, alpha)

    return rgba_png(MASK_SIZE, MASK_SIZE, pixel)


def portrait_mask_resources():
    return [] if MASK_SOURCE == "stock" else [(fnv64(MASK_CUSTOM_NAME), portrait_mask_png())]


TILE_EDGE_NAME = "SupernaturalExpanded.UI.PerkTileEdge.r2"
TILE_EDGE_INSTANCE = fnv64(TILE_EDGE_NAME)
TILE_EDGE_WIDTH, TILE_EDGE_HEIGHT = 84, 90
TILE_EDGE_DENSITY = 2
TILE_EDGE_RADIUS = 6.0
TILE_EDGE_INSET = 1.0
TILE_EDGE_RING = 2.5
TILE_EDGE_GLOW = 5.0
TILE_EDGE_GLOW_PEAK = 0.4
TILE_EDGE_DEPTH = TILE_EDGE_RING + TILE_EDGE_GLOW


def tile_edge_alpha(x, y):
    cx = min(max(x, TILE_EDGE_RADIUS), TILE_EDGE_WIDTH - TILE_EDGE_RADIUS)
    cy = min(max(y, TILE_EDGE_RADIUS), TILE_EDGE_HEIGHT - TILE_EDGE_RADIUS)
    corner = math.hypot(x - cx, y - cy)
    if corner > 0:
        depth = TILE_EDGE_RADIUS - corner
    else:
        depth = min(x, TILE_EDGE_WIDTH - x, y, TILE_EDGE_HEIGHT - y)
    depth -= TILE_EDGE_INSET
    if depth < 0 or depth >= TILE_EDGE_DEPTH:
        return 0.0
    if depth < TILE_EDGE_RING:
        return 1.0
    return TILE_EDGE_GLOW_PEAK * (1 - (depth - TILE_EDGE_RING) / TILE_EDGE_GLOW) ** 2


def tile_edge_png():
    width, height = TILE_EDGE_WIDTH * TILE_EDGE_DENSITY, TILE_EDGE_HEIGHT * TILE_EDGE_DENSITY

    def pixel(column, row):
        alpha = sum(tile_edge_alpha((column + ox) / TILE_EDGE_DENSITY, (row + oy) / TILE_EDGE_DENSITY)
                    for ox in (.25, .75) for oy in (.25, .75)) / 4
        return (255, 255, 255, round(255 * alpha))

    return rgba_png(width, height, pixel)


GRIMOIRE_CATEGORY_NAMES = ("Spells", "Charms", "Curses", "Rituals", "Abilities", "Enchantments")
GRIMOIRE_ICON_DIR = ASSET_ROOT / "assets" / "UI" / "Icons" / "Interface" / "Grimoire"


def grimoire_icon_instance(category):
    if category not in GRIMOIRE_CATEGORY_NAMES:
        raise ValueError("Unknown Grimoire category: " + str(category))
    return fnv64("SupernaturalExpanded.UI.Grimoire.Category." + category)


def grimoire_resources():
    result = []
    for category in GRIMOIRE_CATEGORY_NAMES:
        source = GRIMOIRE_ICON_DIR / (category + ".png")
        data = source.read_bytes()
        if not data.startswith(PNG_SIGNATURE):
            raise ValueError("Grimoire category artwork must be a PNG: " + str(source))
        result.append((grimoire_icon_instance(category), data))
    return result


def clown_icons():
    result = []
    for name in ('ClownObject', 'ClownNearby'):
        data = (ASSET_ROOT / 'assets/UI/Icons/Enchantments' / (name + '.png')).read_bytes()
        if data[:8] != b'\x89PNG\r\n\x1a\n' or struct.unpack_from('>IIBB', data, 16) != (40, 40, 8, 6):
            raise ValueError('Expected a 40px RGBA Clown icon: ' + name)
        result.append((Key(0x2F7D0004, 0, fnv64('Arcana.Moodlet.' + name)), data))
    if result[0][1] == result[1][1]:
        raise ValueError('Duplicate Clown artwork')
    return result


def enchantment_moodlet_icons():
    result = []
    for name in ('EnchantedDaywalker', 'EnchantedGhostGlamour', 'EnchantedMoonbound', 'EnchantedBane',
                 'EnchantedHomeward', 'EnchantedTidebound', 'EnchantedSecondChance', 'EnchantedHexProof', 'EnchantedVigor', 'EnchantedWard', 'EnchantedMisfortune'):
        path = ASSET_ROOT / 'assets/UI/Icons/Enchantments' / (name + '.png')
        if not path.is_file():
            continue
        data = path.read_bytes()
        if data[:8] != PNG_SIGNATURE or struct.unpack_from('>IIBB', data, 16) != (40, 40, 8, 6):
            raise ValueError('Expected a 40px RGBA moodlet icon: ' + name)
        result.append((Key(IMAGE, 0, fnv64('Arcana.Moodlet.' + name)), data))
    return result


def ui_image_resources():
    return (fairy_needs_cover_resources() + grimoire_resources() + halo_resources() + [(TILE_EDGE_INSTANCE, tile_edge_png())]
            + portrait_mask_resources() + star_resources() + glitter_resources())


def fairy_needs_cover_resources():
    """Package the required custom Fairy Dust overlay under its private key."""
    filename = "FairyGracesDustCover.png"
    path = ASSET_ROOT / "assets/UI/Needs" / filename
    data = path.read_bytes()
    if not data.startswith(PNG_SIGNATURE) or len(data) < 33:
        raise ValueError(filename + " must be a PNG")
    width, height = struct.unpack_from(">II", data, 16)
    if width < 1 or height < 1 or width > 2048 or height > 512 or data[25] not in (4, 6):
        raise ValueError(filename + " must have alpha, at most 2048 x 512")
    return [(fnv64("SupernaturalExpandedFairyNeedsDustCover"), data)]


# Journal and Grimoire layouts
def _layout_name(constant):
    text = file_text(PROJECT, "NativeLayouts")
    return re.search(constant + r' = "(\w+)"', text).group(1)


DIALOG = _layout_name("Journal")
HUD_BUTTON = _layout_name("HudButton")
PERK_TOOLTIP = _layout_name("PerkTooltip")
PURCHASE_FLIGHT = _layout_name("PurchaseFlight")

ROOT = 0x53E00001
ENTRY = 0x53E00002
TITLE = 0x53E00003
PORTRAIT = 0x53E00004
PORTRAIT_FRAME = 0x53E00005
SIM_NAME = 0x53E00006
OCCULT_RANK = 0x53E0000C
CLOSE = 0x53E00009
CONTENT = 0x53E0000A
CANCEL = 0x53E0000D
FRAME_UPPER = 0x53E00020
FRAME_LOWER_LEFT = 0x53E00022
FRAME_FOOTER = 0x53E00024
ENTRY_GLYPH = 0x53E0000B
PERK_PULSE = 0x53E000ED
FIRST_TAB = 0x53E00010
GRIMOIRE_FIRST_TAB = 0x53E00180
GRIMOIRE_FIRST_ICON = 0x53E00188
GRIMOIRE_FIRST_CAPTION = 0x53E00190
GRIMOIRE_CATEGORY_BLOCK = 8
GRIMOIRE_LIST_PANEL = 0x53E000D0
GRIMOIRE_LIST_BODY = 0x53E000D1
GRIMOIRE_LIST_TITLE = 0x53E000D2
GRIMOIRE_EMPTY_LIST = 0x53E000D4
GRIMOIRE_TIER_HEADER = 0x53E000D7
GRIMOIRE_COST_HEADER = 0x53E000D8
GRIMOIRE_FIRST_COLUMN_BUTTON = 0x53E000D9
GRIMOIRE_TABLE_HEADER = 0x53E000DC
GRIMOIRE_FIRST_SORT_ARROW = 0x53E000DF
GRIMOIRE_FIRST_SORT_ARROW_DOWN = 0x53E000E2
GRIMOIRE_DESC_PANEL = 0x53E000E5
GRIMOIRE_DESC_BODY = 0x53E000E6
GRIMOIRE_DESC_NAME = 0x53E000E7
GRIMOIRE_DESC_TEXT = 0x53E000E8
GRIMOIRE_DESC_PROMPT = 0x53E000F0
GRIMOIRE_DESC_META = 0x53E000F1
GRIMOIRE_DESC_COST = 0x53E000F2
GRIMOIRE_TYPE_HEADER = 0x53E001A0
GRIMOIRE_TYPE_BUTTON = 0x53E001A1
GRIMOIRE_TYPE_SORT_ARROW = 0x53E001A2
GRIMOIRE_TYPE_SORT_ARROW_DOWN = 0x53E001A3
GRIMOIRE_FIRST_ROW_TYPE = 0x53E001B0
GRIMOIRE_INGREDIENTS_HEADER = 0x53E001C0
GRIMOIRE_INGREDIENTS_BUTTON = 0x53E001C1
GRIMOIRE_INGREDIENTS_SORT_ARROW = 0x53E001C2
GRIMOIRE_INGREDIENTS_SORT_ARROW_DOWN = 0x53E001C3
GRIMOIRE_DESC_INGREDIENTS = 0x53E001C4
GRIMOIRE_DESC_DURATION = 0x53E001C5
GRIMOIRE_DESC_TIER_VALUE = 0x53E001C6
GRIMOIRE_DESC_COST_VALUE = 0x53E001C7
GRIMOIRE_DESC_DURATION_VALUE = 0x53E001C8
GRIMOIRE_FIRST_INSPECTOR_INGREDIENT = 0x53E001D0
GRIMOIRE_FIRST_ROW_INGREDIENT = 0x53E00600
GRIMOIRE_FIRST_ROW = 0x53E00100
GRIMOIRE_ROWS = 15
GRIMOIRE_SCROLL_TRACK = 0x53E00150
GRIMOIRE_SCROLL_THUMB = 0x53E00151
GRIMOIRE_SCROLL_UP = 0x53E00152
GRIMOIRE_SCROLL_DOWN = 0x53E00153
STATUS_PANEL = 0x53E00090
STATUS_PROGRESS = 0x53E000A0
STATUS_POWER = 0x53E000B0
STATUS_SPARKLE_FIRST = 0x53E00260
OV_FRAME = 0x53E00300
OV_HEADER_CELL = 0x53E0030A
OV_HEADER_TITLE = 0x53E0030D
OV_RANK_TITLE = 0x53E0031C
OV_RANK_TEXT = 0x53E0031D
OV_ARTWORK = 0x53E00320
OV_LIFE_ICON = 0x53E00321
OV_LIFE_TITLE = 0x53E00322
OV_LIFE_TEXT = 0x53E00323
OV_RANK_NUMERAL = 0x53E00325
OV_LIFE_ART = 0x53E0032E
OV_LIST_FIRST = 0x53E00340
OV_LIST_STRIDE = 0x40
OV_LIST_ROWS = (6, 8, 8)
OV_KNOWLEDGE_LIST = 2
OV_ROW_CONTROLS = 6
OV_SCROLL_OFFSET = 0x30
OV_HEADING_FONT = "0x062eae0d"
OV_RANK_FONT = "0x062eae0e"
OV_NUMERAL_FONT = "0xaf90b579"
OV_ROW_FONT = "0x062eae08"
OV_KNOWLEDGE_FONT = "0x062eae07"
OV_BODY_FONT = "0x062ead00"
OV_NOTE_FONT = "0x062ead06"
OV_MUTED = "0xff5f78a3"
ROW_RULE = "0xffb4cae3"
LIFE_ICON_SCALE = 3.0
TOOLTIP_ROOT = 0x53E00080
TOOLTIP_TITLE = 0x53E00081
TOOLTIP_TAGLINE = 0x53E00082
TOOLTIP_BODY = 0x53E00083
TOOLTIP_CONFLICT = 0x53E00084
TOOLTIP_FIRST_MODIFIER = 0x53E00085
TOOLTIP_MODIFIERS = 40
CONFLICT_RED = "0xffd03030"
TAGLINE_BLUE = "0xff2d8cd8"

COLLECTION_FRAME = "163462cf3324a2a8"
FRAME_MARGINS = (0.5, 0.5, 0.5, 0.5)
CHECK_STATES = ("7a91827e813bb2f2", "ca45721b0a7fbeba", "7a91827e813bb2f2", "d0c25a031bc3b081")
CHECK_GLOW = "191215ac147a4e1c"
HUD_SPARKLES = ("639e96c213071130", "4d8b5bc6550234a2")
RANK_GLITTER_TILES = 10
SPARK_PARTICLES = 3 * 28
CHECK_GLYPH = "e89ab064542f4db2"
CANCEL_STATES = ("ea7394e86250f782", "56f4ea61adc1888a", "ea7394e86250f782", "5a0bd249bc2251d1")
CANCEL_GLYPH = "a11c98cfe0beff5a"
CANCEL_SIZE = 29
MOODLET_FRAME = ("b28416cfec2c43b9", "fc90ad10698be554", "bee1ac10464f8d1a")
MOODLET_ICON = "cf36dac848cc55c5"
TILE_SIZE = 84
RANKS = 5
CONNECTION_SLOTS = 64
NOTCHES_PER_RANK = 2
RANK_MARKER_SIZE = 40
PORTRAIT_BORDER = "e6b8ca7ff476cb71"
SORT_ASCENDING_ARROW = "424ae4f366bbd963"
SORT_DESCENDING_ARROW = "5cdfce63208c1e46"
ROW_ALTERNATE = "0x70d2ebf7"
SCROLL_UP_ARROW = ("af9e7e2a22f68356", "5d34b6f318ffd075")
SCROLL_DOWN_ARROW = ("27873013b2788c9d", "2ab402b90bf77cc0")
LIST_BODY = "766f8cac65af1d8e"
SURROUND = "1d22a854c78c91b3"
LIST_OUTLINE = "0db945ce1fe0e14f"
HEADER_CELL = "07beea261832de47"
SCROLL_TRACK = "8af6409d7469288c"
SCROLL_THUMB = "07670b7c0c62a8f7"
SCROLL_UP_GLOW = "56e9bf0598ff09f4"
SCROLL_DOWN_GLOW = "749e2dc29314d1c5"
SCROLL_THUMB_GLOW = "04647583b327cbc3"
HEADER_SLICE = (0.45, 0.333333343, 0.45, 0.333333343)
THUMB_SLICE = (0.333333343, 0.5, 0.333333343, 0.5)
DIALOG_BUTTON = ("efcc8e0b112d4903", "7e688206cd0d5395", "efcc8e0b112d4903", "3bae25dd0a39175a")
SIMOLOGY_BUTTON = ("133438cf8a8b7ca1", "61e57a7da8148ebb", "133438cf8a8b7ca1", "93de5313775182c1")
SKILLS_JOURNAL_ICON = "7f53ab12423911b1"
NAVY = "0xff0b246e"
BLUE = "0xff124f92"
def accent(occult):
    return f"0x{dict(PALETTE)[occult]:08x}"
MILESTONE_GREEN = "0x907fcf9f"
BAR_ART = "9c8c7369cf8efcc7"
BAR_GLASS = "56cfed696129b052"
BAR_EDGE = (0.5,) * 4
BAR_GLOW = "1,1"
STATUS_TRACK = "0x%08x" % BAR_TRACK
STATUS_FILL = "0xff2d7bd0"
TABS = 3
IDENTITY_FONT = "0x062eae07"
FOOTER_FONT = "0x062eae0d"


def hex_id(value):
    return f"0x{value:08x}"


def prop(node, name, identifier, kind, value=None, **attributes):
    if value is not None:
        attributes["value"] = str(value)
    return ET.SubElement(node, "prop", name=name, propid=identifier, type=kind, **attributes)


def control(kind, class_id, control_id, flags, export=None, area="0,0,1,1",
            fill="0x00000000", font="0", sound=1):
    node = ET.Element("object", cls=kind, clsid=class_id)
    if export is not None:
        node.set("id", hex_id(export))
    prop(node, "WindowFlags", "0xeec1b000", "uint32", flags)
    prop(node, "ControlID", "0xeec1b001", "uint32", hex_id(control_id))
    prop(node, "CommandID", "0xeec1b002", "uint32", 0)
    prop(node, "Area", "0xeec1b005", "rectf", area)
    prop(node, "FillColor", "0xeec1b006", "uint32", fill)
    prop(node, "ShadeColor", "0xeec1b004", "uint32", "0xffffffff")
    prop(node, "TextFont", "0xeec1b00e", "uint32", font)
    prop(node, "SoundGroup", "0xeec1b010", "uint32", sound)
    return node


def borders(node, name, identifier, values):
    container = prop(node, name, identifier, "struct")
    item = ET.SubElement(container, "struct", cls="Borders", clsid="Borders")
    for index, (side, value) in enumerate(zip(("Left", "Top", "Right", "Bottom"), values), 1):
        prop(item, side, str(index), "float", value)


def image_key(instance):
    return f"2f7d0004:00000000:{instance}" if instance else ""


def standard_drawable(images, stretch="2", edge=(0.333333343,) * 4, glow_mask=None, glow_scale="1.1,1.1"):
    node = ET.Element("object", cls="StdDrawable", clsid="0xb03c196f")
    image_list = prop(node, "Image", "0x0f3ac75e", "image", count="8")
    for image in images + ("",) * (8 - len(images)):
        ET.SubElement(image_list, "value", type="image", key=image_key(image))
    masks = prop(node, "DrawMask", "0x0f3c000f", "image", count="8")
    for _ in range(8):
        ET.SubElement(masks, "value", type="image", key="")
    prop(node, "HitMask", "0x0f3c000d", "hitmask")
    prop(node, "ScaleType", "0xef3c000a", "uint32", stretch)
    prop(node, "ScaleFactor", "0xef3c000b", "pointf", "1,1")
    borders(node, "ScaleArea", "0xef3c000c", edge)
    prop(node, "GlowType", "0x0f3c0010", "uint32", 2)
    if glow_mask:
        prop(node, "GlowMask", "0x0f3c0011", "image", key=image_key(glow_mask))
    prop(node, "GlowScale", "0x0f3c0012", "pointf", glow_scale)
    prop(node, "GlowColor", "0x0f3c0013", "uint32", "0xffffffff")
    return node


def portrait_frame_drawable():
    face = standard_drawable((PORTRAIT_BORDER,))
    face.find("prop[@name='GlowType']").set("value", "1")
    face.find("prop[@name='GlowColor']").set("value", "0x506c9bdb")
    face.find("prop[@name='GlowScale']").set("value", "1.035,1.035")
    return face


def image_drawable(image=None, fixed=False, scale=1, horizontal=3, mask=None):
    node = ET.Element("object", cls="ImageDrawable", clsid="0xcf3c4eae")
    if image:
        prop(node, "Image", "0x4f3c4a26", "image", key=image_key(image))
    if mask:
        prop(node, "DrawMask", "0x4f3c4a2c", "image", key=image_key(mask))
    prop(node, "AlignmentHorizontal", "0x4f3c4a29", "uint32", horizontal)
    prop(node, "AlignmentVertical", "0x4f3c4a28", "uint32", 3)
    prop(node, "ImageDrawableFlags", "0x4f3c4a27", "uint32", "0x00000003" if fixed else "0x00000000")
    prop(node, "Tiling", "0x4f3c4a2a", "uint32", 0)
    prop(node, "Scale", "0x4f3c4a2b", "float", scale)
    return node


def window(identifier, drawable=None, fill="0x00000000", flags="0x00002013", shade=None):
    node = control("Window", "0x4ec1b8d8", identifier, flags, fill=fill)
    if shade is not None:
        node.find("prop[@name='ShadeColor']").set("value", shade)
    if drawable is not None:
        prop(node, "FillDrawable", "0xeec1b007", "object").append(drawable)
    return node


def label(identifier, font="0x062eae06", color=NAVY, top=False, align=0, export=None, area="0,0,1,1",
          flags="0x00002013", multiline=False):
    node = control("Text", "0x6f15f51b", identifier, flags, export=export, area=area, font=font)
    borders(node, "TextBorder", "0x6f43fcce", (0, 0, 0, 0))
    prop(node, "TextColor", "0x6f43fccd", "uint32", color)
    prop(node, "HorizontalAlign", "0x6f43fccf", "uint32", align)
    prop(node, "VerticalAlign", "0x6f43fcd0", "uint32", 0 if top else 1)
    prop(node, "WordWrap", "0x6f43fcd1", "uint32", 4 if top else 0)
    prop(node, "Overflow", "0x6f43fcd2", "uint32", 1 if multiline else 2)
    return node


def button(identifier, hud=False, grimoire=False, tab=False):
    if hud:
        node = control("Button", "0xeeefe2c3", identifier, "0x0000200a",
                       export=1, area="0,0,36,30", font="0x062eae00", sound=4)
        drawing = standard_drawable(SIMOLOGY_BUTTON)
        glyph = window(ENTRY_GLYPH, image_drawable(SKILLS_JOURNAL_ICON, fixed=True), flags="0x00002003")
        glyph.find("prop[@name='Area']").set("value", "0,0,36,30")
        glyph.find("prop[@name='ShadeColor']").set("value", "0xff5278ad")
        children = prop(node, "Children", "0xeec1b00b", "object", count="2")
        children.append(glyph)
        children.append(window(PERK_PULSE, image_drawable(f"{HALO_INSTANCE:016x}"), flags="0x00002012"))
    else:
        node = control("Button", "0xeeefe2c3", identifier, "0x0000200a",
                       font="0x062eae06", sound=2)
        normal, disabled, highlighted, pressed = SIMOLOGY_BUTTON
        if tab:
            states = (normal, disabled, highlighted, normal)
            drawing = standard_drawable(states * 2)
        else:
            drawing = standard_drawable(SIMOLOGY_BUTTON + (pressed, disabled, highlighted, pressed))
    if grimoire and not hud:
        node.find("prop[@name='ShadeColor']").set("value", "0xff9ec1e4")
    prop(node, "ButtonFlags", "0xeec1d002", "uint32", 0)
    prop(node, "ButtonStateFlags", "0xeec1d001", "uint32", 0)
    prop(node, "ButtonDrawable", "0xeec1b007", "object").append(drawing)
    prop(node, "Alignment", "0xeec1d004", "uint32", 1)
    borders(node, "CaptionBorder", "0xeec1d006", (1, 1, 1, 1))
    prop(node, "CaptionOffset", "0xeec1d00a", "pointf", "0,0")
    colors = prop(node, "CaptionColors", "0xeec1d00b", "uint32", count="8")
    for color in ((NAVY,) * 8 if tab else (NAVY, "0xff536987", NAVY, NAVY) * 2):
        ET.SubElement(colors, "value").text = color
    prop(node, "CaptionHAlign", "0xeec1d00c", "uint32", 1)
    prop(node, "CaptionVAlign", "0xeec1d00d", "uint32", 1)
    return node


def native_button(identifier, drawing):
    node = control("Button", "0xeeefe2c3", identifier, "0x0000200a",
                   fill="0x00000000", font="0x062eae06", sound=2)
    prop(node, "ButtonFlags", "0xeec1d002", "uint32", 0)
    prop(node, "ButtonStateFlags", "0xeec1d001", "uint32", 0)
    prop(node, "ButtonDrawable", "0xeec1b007", "object").append(drawing)
    prop(node, "Alignment", "0xeec1d004", "uint32", 1)
    borders(node, "CaptionBorder", "0xeec1d006", (0, 0, 0, 0))
    prop(node, "CaptionOffset", "0xeec1d00a", "pointf", "0,0")
    return node


def list_header(identifier):
    return window(identifier, standard_drawable((HEADER_CELL,), edge=HEADER_SLICE),
                  flags="0x00002003")


def sort_button(identifier):
    drawing = standard_drawable(("", "", HEADER_CELL, HEADER_CELL), edge=HEADER_SLICE)
    node = native_button(identifier, drawing)
    node.find("prop[@name='ShadeColor']").set("value", "0x30305480")
    return node


def scroll_arrow_button(identifier, images, glow_mask):
    return native_button(identifier, standard_drawable(
        (images[0], "", "", images[1]), stretch="1", glow_mask=glow_mask))


def scroll_thumb_button(identifier):
    return native_button(identifier, standard_drawable(
        (SCROLL_THUMB,), stretch="2", edge=THUMB_SLICE, glow_mask=SCROLL_THUMB_GLOW))


def list_body(identifier):
    return window(identifier, standard_drawable((LIST_BODY,)), flags="0x00002003")


def icon_glyph(image, scale, colors):
    glyph = ET.Element("object", cls="IconDrawable", clsid="0xbf7bfe30")
    prop(glyph, "Image", "0x4f3c4a26", "image", key=image_key(image))
    prop(glyph, "AlignmentHorizontal", "0x4f3c4a29", "uint32", 3)
    prop(glyph, "AlignmentVertical", "0x4f3c4a28", "uint32", 3)
    prop(glyph, "ImageDrawableFlags", "0x4f3c4a27", "uint32", "0x00000003")
    prop(glyph, "Scale", "0x4f3c4a2a", "float", scale)
    states = prop(glyph, "StateColors", "0x4f3c4a2b", "uint32", count="8")
    for color in colors:
        ET.SubElement(states, "value").text = color
    return glyph


def state_button(identifier, size, font, drawing):
    node = control("Button", "0xeeefe2c3", identifier, "0x0000200a",
                   area=f"0,0,{size},{size}", font=font, sound=2)
    prop(node, "ButtonFlags", "0xeec1d002", "uint32", 0)
    prop(node, "ButtonStateFlags", "0xeec1d001", "uint32", 0)
    prop(node, "ButtonDrawable", "0xeec1b007", "object").append(drawing)
    prop(node, "Alignment", "0xeec1d004", "uint32", 1)
    borders(node, "CaptionBorder", "0xeec1d006", (1, 1, 1, 1))
    prop(node, "CaptionOffset", "0xeec1d00a", "pointf", "0,0")
    colors = prop(node, "CaptionColors", "0xeec1d00b", "uint32", count="8")
    for color in (NAVY, "0xff536987", NAVY, NAVY) * 2:
        ET.SubElement(colors, "value").text = color
    prop(node, "CaptionHAlign", "0xeec1d00c", "uint32", 1)
    prop(node, "CaptionVAlign", "0xeec1d00d", "uint32", 1)
    return node


def hover_glow(node, color="0x22000000", time=0.12, interpolation=0, ease_in=0):
    glow = ET.Element("object", cls="GlowModulate", clsid="0xa03be1de")
    for name, identifier, kind, value in (
        ("EffectGroupID", "0x4f2b000a", "uint32", 0),
        ("Time", "0x4f2b0000", "float", time),
        ("Delay", "0x4f2b0008", "float", 0),
        ("EndDelay", "0x4f2b0009", "float", 0),
        ("Trigger", "0x4f2b0001", "uint32", 4),
        ("InterpolationType", "0x4f2b0002", "uint32", interpolation),
        ("Ease-In", "0x4f2b0003", "float", ease_in),
        ("Ease-Out", "0x4f2b0004", "float", 0),
        ("Damping", "0x4f2b0005", "float", 0.1),
        ("Autoloop", "0x4f2b0006", "bool", "False"),
        ("LoopType", "0x4f2b0007", "uint32", 0),
        ("Color1", "0xa03be100", "uint32", "0x00000000"),
        ("Color2", "0xa03be101", "uint32", color),
    ):
        prop(glow, name, identifier, kind, value)
    winprocs = node.find("prop[@name='WinProcs']")
    if winprocs is None:
        winprocs = prop(node, "WinProcs", "0xeec1b00c", "object", count="1")
    else:
        winprocs.set("count", str(int(winprocs.get("count", "0")) + 1))
    winprocs.append(glow)
    return node


def tile(identifier):
    normal, hover, _, pressed = DIALOG_BUTTON
    node = state_button(identifier, TILE_SIZE, "0x062eae06", standard_drawable(
        (normal, hover, hover, pressed) * 2))
    return hover_glow(node, "0x16000000")


def perk_icon(identifier, art=None):
    return hover_glow(window(identifier, image_drawable(f"{art[1]:016x}" if art else MOODLET_ICON)), "0x12ffffff")


def tile_edge(identifier):
    return window(identifier, image_drawable(f"{TILE_EDGE_INSTANCE:016x}"), flags="0x00002012")


def marker(identifier):
    normal, hover, pressed = MOODLET_FRAME
    return state_button(identifier, RANK_MARKER_SIZE, "0x062eae07", standard_drawable(
        (normal, normal, hover, pressed, pressed, normal, hover, pressed), stretch="1"))


def checkmark(identifier):
    node = control("Sims3IconButton", "0x062569a8", identifier, "0x0000200b",
                   area="0,0,56,56", fill="0xff7f7f7f", sound=2)
    hover_glow(node, "0xff404040", 0.25)
    prop(node, "ButtonFlags", "0xeec1d002", "uint32", "0x00000000")
    prop(node, "ButtonStateFlags", "0xeec1d001", "uint32", "0x00000000")

    frame = standard_drawable(CHECK_STATES, stretch="1")
    frame.find("prop[@name='HitMask']").set("key", image_key(CHECK_STATES[0]))
    frame.find("prop[@name='GlowType']").set("value", "5")
    glow_mask = ET.Element("prop", name="GlowMask", propid="0x0f3c0011", type="image", key=image_key(CHECK_GLOW))
    frame.insert(list(frame).index(frame.find("prop[@name='GlowScale']")), glow_mask)
    frame.find("prop[@name='GlowColor']").set("value", "0xff404040")

    glyph = icon_glyph(CHECK_GLYPH, 0.9,
                       ("0xff002d74", "0xff7a89a2", "0xff002d74", "0xffffffff") + ("0xffffffff",) * 4)

    drawing = ET.Element("object", cls="IconButtonMultiDrawable", clsid="0xb03c197f")
    layers = prop(drawing, "Drawables", "0x0f3ac75f", "object", count="3")
    layers.extend([frame, glyph])
    ET.SubElement(layers, "value", type="object")
    prop(node, "ButtonDrawable", "0xeec1b007", "object").append(drawing)
    prop(node, "Alignment", "0xeec1d004", "uint32", 1)
    borders(node, "CaptionBorder", "0xeec1d006", (1, 1, 1, 1))
    prop(node, "CaptionOffset", "0xeec1d00a", "pointf", "1,1")
    captions = prop(node, "CaptionColors", "0xeec1d00b", "uint32", count="8")
    for _ in range(8):
        ET.SubElement(captions, "value").text = "0xff000000"
    prop(node, "CaptionHAlign", "0xeec1d00c", "uint32", 1)
    prop(node, "CaptionVAlign", "0xeec1d00d", "uint32", 1)
    prop(node, "CaptionWrap", "0xeec1d00e", "uint32", 0)
    prop(node, "CaptionOverflow", "0xeec1d00f", "uint32", 3)
    prop(node, "ButtonType", "0xeec1d003", "uint32", 1)
    prop(node, "ButtonGroupID", "0xeec1d005", "uint32", 0)
    return node


def cancel_button(identifier):
    node = control("Sims3IconButton", "0x062569a8", identifier, "0x0000200b",
                   area=f"0,0,{CANCEL_SIZE},{CANCEL_SIZE}", fill="0xff7f7f7f", sound=2)
    hover_glow(node, "0x3accedff", 0.23, interpolation=1, ease_in=0.8)
    prop(node, "ButtonFlags", "0xeec1d002", "uint32", "0x00000000")
    prop(node, "ButtonStateFlags", "0xeec1d001", "uint32", "0x00000000")

    frame = standard_drawable(CHECK_STATES, stretch="1", glow_mask=CHECK_GLOW, glow_scale="1.15,1.15")
    frame.find("prop[@name='HitMask']").set("key", image_key(CHECK_STATES[0]))
    frame.find("prop[@name='GlowColor']").set("value", "0x4dffffff")

    glyph = icon_glyph(CANCEL_GLYPH, 0.85,
                       ("0xff002d74", "0xff7a89a2", "0xff002d74", "0xffffffff") + ("0xffffffff",) * 4)

    drawing = ET.Element("object", cls="IconButtonMultiDrawable", clsid="0xb03c197f")
    layers = prop(drawing, "Drawables", "0x0f3ac75f", "object", count="3")
    layers.extend([frame, glyph])
    ET.SubElement(layers, "value", type="object")
    prop(node, "ButtonDrawable", "0xeec1b007", "object").append(drawing)
    prop(node, "Alignment", "0xeec1d004", "uint32", 1)
    borders(node, "CaptionBorder", "0xeec1d006", (1, 1, 1, 1))
    prop(node, "CaptionOffset", "0xeec1d00a", "pointf", "1,1")
    captions = prop(node, "CaptionColors", "0xeec1d00b", "uint32", count="8")
    for _ in range(8):
        ET.SubElement(captions, "value").text = "0xff000000"
    prop(node, "CaptionHAlign", "0xeec1d00c", "uint32", 1)
    prop(node, "CaptionVAlign", "0xeec1d00d", "uint32", 1)
    prop(node, "CaptionWrap", "0xeec1d00e", "uint32", 0)
    prop(node, "CaptionOverflow", "0xeec1d00f", "uint32", 3)
    prop(node, "ButtonType", "0xeec1d003", "uint32", 1)
    prop(node, "ButtonGroupID", "0xeec1d005", "uint32", 0)
    return node


def frame_piece(identifier, two_faces=False):
    clip = window(identifier, flags="0x00002413")
    faces = [window(identifier + 1, standard_drawable((COLLECTION_FRAME,), edge=FRAME_MARGINS))]
    if two_faces:
        faces.append(window(identifier + 2, standard_drawable((COLLECTION_FRAME,), edge=FRAME_MARGINS),
                            flags="0x00002012"))
    prop(clip, "Children", "0xeec1b00b", "object", count=str(len(faces))).extend(faces)
    return clip


def help_face(identifier):
    return window(identifier, standard_drawable(CHECK_STATES, stretch="1"),
                  flags="0x00002003")


def help_question(identifier):
    return label(identifier, font=FOOTER_FONT, color="0xff002d74",
                 align=1, flags="0x00002003")


def panel(identifier, flags="0x00002013"):
    return window(identifier, standard_drawable(("cb261762f82ba3fa",)), flags=flags)


def list_outline(identifier, flags="0x00002013"):
    return window(identifier, standard_drawable((LIST_OUTLINE,)), flags=flags)


def surround_panel(identifier, flags="0x00002013"):
    return window(identifier, standard_drawable((SURROUND,)), flags=flags)


def cost_icon(identifier):
    node = window(identifier, image_drawable(SKILLS_JOURNAL_ICON))
    node.find("prop[@name='ShadeColor']").set("value", BLUE)
    return node


def milestone(identifier):
    return window(identifier, fill=MILESTONE_GREEN)


def status_sparkle(identifier, image, shade):
    return window(identifier, image_drawable(image), flags="0x00002412", shade=shade)


def sparkler_overlay(page):
    overlay = window(page(119), flags="0x00002412")
    children = prop(overlay, "Children", "0xeec1b00b", "object", count=str(SPARK_PARTICLES))
    children.extend(window(page(120 + i), image_drawable(f"{STAR_INSTANCE:016x}"),
                           flags="0x00002012") for i in range(SPARK_PARTICLES))
    return overlay


def rank_glitter_clip(page):
    clip = window(page(40), flags="0x00002412")
    children = prop(clip, "Children", "0xeec1b00b", "object", count=str(RANK_GLITTER_TILES))
    children.extend(window(page(41 + i), image_drawable(f"{GLITTER_BODY_INSTANCE:016x}"),
                           flags="0x00002012") for i in range(RANK_GLITTER_TILES))
    return clip


def rank_glitter_tip(page):
    clip = window(page(64), flags="0x00002412")
    prop(clip, "Children", "0xeec1b00b", "object", count="1").append(
        window(page(65), image_drawable(f"{GLITTER_TIP_INSTANCE:016x}")))
    return clip


def sparkle_clip(first):
    clip = window(first, flags="0x00002412")
    prop(clip, "Children", "0xeec1b00b", "object", count=str(len(HUD_SPARKLES))).extend(
        status_sparkle(STATUS_SPARKLE_FIRST + layer, image, shade)
        for layer, (image, shade) in enumerate(zip(HUD_SPARKLES, ("0xc8ffffff", "0xe0ffffff")))
    )
    return clip


def bar_drawable(image):
    face = standard_drawable((image,), stretch="2", edge=BAR_EDGE, glow_scale=BAR_GLOW)
    face.find("prop[@name='GlowType']").set("value", "0")
    return face


def status_row(first, default_icon=None, glint=False):
    icon, text, value, gloss, fill, track = range(first, first + 6)
    fill_clip = window(first + 6, flags="0x00002412")
    prop(fill_clip, "Children", "0xeec1b00b", "object", count="1").append(
        window(fill, bar_drawable(BAR_ART), shade=STATUS_FILL))
    return [
        window(gloss, bar_drawable(BAR_GLASS)),
        *([sparkle_clip(first + 8)] if glint else []),
        fill_clip,
        window(track, bar_drawable(BAR_ART), shade=STATUS_TRACK),
        window(icon, image_drawable(default_icon)),
        label(text),
        label(value, align=2),
    ]


def tree_controls(tree):
    perks = range(len(tree.catalog()))
    art = icons(tree)
    ids = tree.id
    page = lambda slot: ids(6, slot)
    front = [
        *(label(ids(11, i), font="0x062eae07", align=1, flags="0x00002012") for i in range(tree.paths)),
        sparkler_overlay(page),
        rank_glitter_tip(page),
        help_question(page(6)),
        help_face(page(10)),
        label(page(7), font=FOOTER_FONT, align=2),
        *(milestone(page(16 + n)) for n in range((RANKS - 1) * NOTCHES_PER_RANK * 3)),
        cost_icon(page(8)),
        label(page(9), font=FOOTER_FONT),
        label(page(14), font=FOOTER_FONT, color=BLUE),
        *([window(page(12), image_drawable(f"{STAR_INSTANCE:016x}"), flags="0x00002012", shade=NAVY)] if tree.ultimate else []),
        *(marker(ids(5, i)) for i in range(RANKS + (1 if tree.ultimate else 0))),
        *(tile_edge(ids(9, i)) for i in perks),
        *(label(ids(1, i), align=1) for i in perks),
        *(window(ids(2, i), standard_drawable((DIALOG_BUTTON[0],))) for i in perks),
        *(label(ids(3, i), align=1) for i in perks),
        *(cost_icon(ids(7, i)) for i in perks),
        *(window(ids(4, i), fill="0xffd9eaf6") for i in perks),
        *(perk_icon(ids(8, i), art.get(i)) for i in perks),
    ]
    middle = [
        *(tile(ids(0, i)) for i in perks),
    ]
    back = [
        *(window(ids(10, i), fill="0xffffffff", flags="0x00002012") for i in range(CONNECTION_SLOTS) if tree.ultimate),
        rank_glitter_clip(page),
        window(page(1), fill=accent(tree.occult)),
        window(page(0), fill="0xffc1d7ed"),
        surround_panel(page(11)),
    ]
    return front, middle, back


def transparent_button(identifier):
    return native_button(identifier, standard_drawable(("", "", "", "")))


def grimoire_controls():
    controls = [
        label(GRIMOIRE_LIST_TITLE, font="0x062eae06", color=NAVY,
              align=1, flags="0x00002003"),
        label(GRIMOIRE_TIER_HEADER, font="0x062eae06", color=NAVY,
              align=1, flags="0x00002003"),
        label(GRIMOIRE_COST_HEADER, font="0x062eae06", color=NAVY,
              align=1, flags="0x00002003"),
        label(GRIMOIRE_TYPE_HEADER, font="0x062eae06", color=NAVY,
              align=1, flags="0x00002003"),
        label(GRIMOIRE_INGREDIENTS_HEADER, font="0x062eae06", color=NAVY, align=1, flags="0x00002003"),
        label(GRIMOIRE_DESC_INGREDIENTS, font="0x062eae06", color=OV_MUTED, flags="0x00002003"),
        label(GRIMOIRE_DESC_DURATION, color=OV_MUTED, flags="0x00002003"),
        label(GRIMOIRE_DESC_TIER_VALUE, color=OV_MUTED, flags="0x00002003"),
        label(GRIMOIRE_DESC_COST_VALUE, color=OV_MUTED, flags="0x00002003"),
        label(GRIMOIRE_DESC_DURATION_VALUE, color=OV_MUTED, flags="0x00002003"),
        label(GRIMOIRE_EMPTY_LIST, font="0x062eae06", color=NAVY,
              align=1, flags="0x00002003"),
        label(GRIMOIRE_DESC_NAME, font="0x062eae07", color=NAVY,
              align=0, flags="0x00002003"),
        label(GRIMOIRE_DESC_META, font="0x062eae06", color=OV_MUTED,
              align=0, flags="0x00002003"),
        label(GRIMOIRE_DESC_COST, font="0x062eae06", color=OV_MUTED,
              align=0, flags="0x00002003"),
        label(GRIMOIRE_DESC_PROMPT, font=OV_NOTE_FONT, color=OV_MUTED,
              align=1, flags="0x00002003"),
        label(GRIMOIRE_DESC_TEXT, font="0x062eae06", color=NAVY,
              top=True, flags="0x00002403", multiline=True),
    ]
    for i in range(3):
        controls.append(window(GRIMOIRE_FIRST_SORT_ARROW + i,
                               image_drawable(SORT_ASCENDING_ARROW, fixed=True, horizontal=2),
                               flags="0x00002003"))
        controls.append(window(GRIMOIRE_FIRST_SORT_ARROW_DOWN + i,
                               image_drawable(SORT_DESCENDING_ARROW, fixed=True, horizontal=2),
                               flags="0x00002003"))
    controls += [
        window(GRIMOIRE_TYPE_SORT_ARROW, image_drawable(SORT_ASCENDING_ARROW, fixed=True, horizontal=2), flags="0x00002003"),
        window(GRIMOIRE_TYPE_SORT_ARROW_DOWN, image_drawable(SORT_DESCENDING_ARROW, fixed=True, horizontal=2), flags="0x00002003"),
        sort_button(GRIMOIRE_TYPE_BUTTON),
    ]
    controls += [
        window(GRIMOIRE_INGREDIENTS_SORT_ARROW, image_drawable(SORT_ASCENDING_ARROW, fixed=True, horizontal=2), flags="0x00002003"),
        window(GRIMOIRE_INGREDIENTS_SORT_ARROW_DOWN, image_drawable(SORT_DESCENDING_ARROW, fixed=True, horizontal=2), flags="0x00002003"),
        sort_button(GRIMOIRE_INGREDIENTS_BUTTON),
    ]
    for i in range(4):
        controls.append(label(GRIMOIRE_FIRST_INSPECTOR_INGREDIENT + i, color=NAVY, flags="0x00002003"))
    for i in range(GRIMOIRE_ROWS):
        for ingredient in range(4):
            controls.append(label(GRIMOIRE_FIRST_ROW_INGREDIENT + i * 4 + ingredient, color=NAVY, flags="0x00002003"))
        controls.append(label(GRIMOIRE_FIRST_ROW_TYPE + i, font="0x062eae06", color=NAVY,
                              align=1, flags="0x00002003"))
        base = GRIMOIRE_FIRST_ROW + 5 * i
        controls += [
            label(base + 2, font="0x062eae06", color=NAVY,
                  align=1, flags="0x00002003"),
            label(base + 3, font="0x062eae06", color=NAVY,
                  align=1, flags="0x00002003"),
            label(base + 4, font="0x062eae06", color=NAVY,
                  align=1, flags="0x00002003"),
            transparent_button(base + 1),
            window(base, fill="0x00000000" if i % 2 == 0 else ROW_ALTERNATE,
                   flags="0x00002003"),
        ]
    controls += [
        scroll_arrow_button(GRIMOIRE_SCROLL_UP, SCROLL_UP_ARROW, SCROLL_UP_GLOW),
        scroll_arrow_button(GRIMOIRE_SCROLL_DOWN, SCROLL_DOWN_ARROW, SCROLL_DOWN_GLOW),
        scroll_thumb_button(GRIMOIRE_SCROLL_THUMB),
        window(GRIMOIRE_SCROLL_TRACK, standard_drawable((SCROLL_TRACK,)), flags="0x00002013"),
    ]
    for i in range(3):
        controls.append(sort_button(GRIMOIRE_FIRST_COLUMN_BUTTON + i))
    # Draw the complete native outline over the header fill, behind its labels and hit targets.
    controls.append(list_outline(GRIMOIRE_LIST_PANEL))
    controls.append(list_header(GRIMOIRE_TABLE_HEADER))
    for i, category in enumerate(GRIMOIRE_CATEGORY_NAMES):
        controls.append(label(GRIMOIRE_FIRST_CAPTION + i, font="0x062eae06",
                              color=NAVY, align=1, flags="0x00002003"))
        art = f"{grimoire_icon_instance(category):016x}"
        controls.append(window(GRIMOIRE_FIRST_ICON + i,
                               image_drawable(art, fixed=False), flags="0x00002003"))
    for i in range(len(GRIMOIRE_CATEGORY_NAMES)):
        controls.append(button(GRIMOIRE_FIRST_TAB + i, grimoire=True))
    controls += [
        list_outline(GRIMOIRE_DESC_PANEL, flags="0x00002003"),
        list_body(GRIMOIRE_DESC_BODY),
        list_body(GRIMOIRE_LIST_BODY),
    ]
    return controls


def overview_list(first, rows, font=OV_ROW_FONT):
    track, thumb, up, down, empty = (first + OV_SCROLL_OFFSET + i for i in range(5))
    controls = [
        label(empty, font=OV_NOTE_FONT, color=OV_MUTED, align=1),
        scroll_arrow_button(up, SCROLL_UP_ARROW, SCROLL_UP_GLOW),
        scroll_arrow_button(down, SCROLL_DOWN_ARROW, SCROLL_DOWN_GLOW),
        scroll_thumb_button(thumb),
        window(track, standard_drawable((SCROLL_TRACK,)), flags="0x00002003"),
    ]
    for row in range(rows):
        base = first + row * OV_ROW_CONTROLS
        controls += [
            label(base + 1, font=font, color=NAVY),
            label(base + 2, font=font, color=BLUE, align=1),
            label(base + 3, font=font, color=NAVY, align=2),
            window(base, image_drawable(MOODLET_ICON)),
            window(base + 4, fill=ROW_RULE),
            window(base + 5, flags="0x00002003"),
        ]
    return controls


def overview_controls():
    controls = []
    for index, rows in enumerate(OV_LIST_ROWS):
        controls += overview_list(OV_LIST_FIRST + index * OV_LIST_STRIDE, rows,
                                  OV_KNOWLEDGE_FONT if index == OV_KNOWLEDGE_LIST else OV_ROW_FONT)
    controls += [
        label(OV_RANK_NUMERAL, font=OV_NUMERAL_FONT, color=NAVY, align=1),
        label(OV_RANK_TITLE, font=OV_RANK_FONT, color=NAVY),
        label(OV_RANK_TEXT, font=OV_BODY_FONT, color=NAVY, top=True, flags="0x00002413", multiline=True),
        window(OV_ARTWORK, image_drawable(), flags="0x00002012"),
        window(OV_LIFE_ART, image_drawable(), flags="0x00002012"),
        window(OV_LIFE_ICON, image_drawable(fixed=True, scale=LIFE_ICON_SCALE), flags="0x00002012"),
        label(OV_LIFE_TITLE, font=OV_HEADING_FONT, color=NAVY),
        label(OV_LIFE_TEXT, font=OV_BODY_FONT, color=NAVY, top=True, flags="0x00002413", multiline=True),
    ]
    controls += [label(OV_HEADER_TITLE + i, font=OV_HEADING_FONT, color=NAVY, align=1) for i in range(3)]
    controls += [list_header(OV_HEADER_CELL + i) for i in range(3)]
    for panel_index in range(5):
        controls.append(list_outline(OV_FRAME + 2 * panel_index))
        controls.append(list_body(OV_FRAME + 2 * panel_index + 1))
    return controls


def dialog():
    root = control("Dialog", "0x0f0b8b73", ROOT, "0x0000200e",
                   export=1, area="0,0,896,546", fill="0x00000000")
    pages = [tree_controls(tree) for tree in PAGES]
    front = [control for page in pages for control in page[0]]
    middle = [control for page in pages for control in page[1]]
    back = [control for page in pages for control in page[2]]
    children = [
        checkmark(CLOSE),
        cancel_button(CANCEL),
        label(TITLE, font=IDENTITY_FONT),
        label(SIM_NAME, font=IDENTITY_FONT, color=BLUE),
        label(OCCULT_RANK, font=IDENTITY_FONT, color=BLUE),
        window(PORTRAIT, image_drawable(mask=portrait_mask_key())),
        window(PORTRAIT_FRAME, portrait_frame_drawable()),
        *status_row(STATUS_PROGRESS, SKILLS_JOURNAL_ICON),
        *status_row(STATUS_POWER, glint=True),
        surround_panel(STATUS_PANEL, flags="0x00002003"),
        *(button(FIRST_TAB + i, tab=True) for i in range(TABS)),
        *grimoire_controls(),
        *overview_controls(),
        *front,
        *middle,
        *back,
        surround_panel(CONTENT, flags="0x00002003"),
        frame_piece(FRAME_UPPER),
        frame_piece(FRAME_LOWER_LEFT),
        frame_piece(FRAME_FOOTER, two_faces=True),
    ]
    prop(root, "Children", "0xeec1b00b", "object", count=str(len(children))).extend(children)
    prop(root, "DialogFlags", "0xeec2a002", "uint32", 0)
    prop(root, "DialogDrawable", "0xeec1b007", "object").append(standard_drawable(("",)))
    prop(root, "MinWidth", "0xeec2a009", "float", 0)
    prop(root, "MinHeight", "0xeec2a00a", "float", 0)
    prop(root, "MaxWidth", "0xeec2a00b", "float", 10000)
    prop(root, "MaxHeight", "0xeec2a00c", "float", 10000)
    borders(root, "ClientAreaBorder", "0xeec2a003", (3, 3, 3, 3))
    return root


def purchase_flight():
    root = window(0x53E00200, image_drawable(SKILLS_JOURNAL_ICON), flags="0x00002012")
    root.set("id", hex_id(1))
    root.find("prop[@name='Area']").set("value", "0,0,64,64")
    return root


def perk_tooltip():
    root = panel(TOOLTIP_ROOT, flags="0x00002012")
    root.set("id", hex_id(1))
    root.find("prop[@name='Area']").set("value", "0,0,340,120")
    texts = [
        label(TOOLTIP_TITLE, font="0x062eae07", top=True, area="10,10,330,28"),
        label(TOOLTIP_TAGLINE, color=TAGLINE_BLUE, top=True, area="10,30,330,46"),
        label(TOOLTIP_BODY, top=True, area="10,52,330,110"),
        label(TOOLTIP_CONFLICT, color=CONFLICT_RED, top=True, area="10,112,330,128"),
    ]
    texts.extend(label(TOOLTIP_FIRST_MODIFIER + i, top=True, flags="0x00002012")
                 for i in range(TOOLTIP_MODIFIERS))
    for text in texts:
        text.find("prop[@name='Overflow']").set("value", "0")
    prop(root, "Children", "0xeec1b00b", "object", count=str(len(texts))).extend(texts)
    return root


def encode(root):
    graph = ET.Element("graph", {"class": "Layout", "type": "Layout"})
    graph.append(root)
    ET.indent(graph)
    return b"\xef\xbb\xbf" + ET.tostring(graph, encoding="utf-8", xml_declaration=True)


def absorb_name_cell():
    root = window(0x53E00A03, flags="0x00002413")
    root.set("id", hex_id(1))
    root.find("prop[@name='Area']").set("value", "0,0,260,76")
    children = prop(root, "Children", "0xeec1b00b", "object", count="2")
    image = window(2, image_drawable(), flags="0x00002013")
    image.find("prop[@name='Area']").set("value", "8,22,40,54")
    children.append(image)
    name = label(1, area="50,4,252,72", multiline=True)
    name.find("prop[@name='WordWrap']").set("value", "4")
    children.append(name)
    return root


def absorb_description_cell():
    root = window(0x53E00A02, flags="0x00002413")
    root.set("id", hex_id(1))
    root.find("prop[@name='Area']").set("value", "0,0,450,76")
    text = label(1, font="0x062eae06", area="10,6,440,70", multiline=True)
    text.find("prop[@name='WordWrap']").set("value", "4")
    prop(root, "Children", "0xeec1b00b", "object", count="1").append(text)
    return root


def choice_short_name_cell():
    root = absorb_name_cell()
    root.find("prop[@name='Area']").set("value", "0,0,230,76")
    name = next(c for c in root.findall("prop[@name='Children']/object") if c.get("cls") == "Text")
    name.find("prop[@name='Area']").set("value", "50,4,222,72")
    return root


def choice_metadata_cell():
    root = window(0x53E00A06, flags="0x00002413")
    root.set("id", hex_id(1))
    root.find("prop[@name='Area']").set("value", "0,0,100,76")
    text = label(1, area="4,4,96,72", align=1, multiline=True)
    text.find("prop[@name='WordWrap']").set("value", "4")
    prop(root, "Children", "0xeec1b00b", "object", count="1").append(text)
    return root


def choice_short_description_cell():
    root = absorb_description_cell()
    root.find("prop[@name='Area']").set("value", "0,0,380,76")
    root.find("prop[@name='Children']/object/prop[@name='Area']").set("value", "10,6,370,70")
    return root


def absorb_benefit():
    return label(0x53E00A04, font="0x062eae07", top=True, align=1,
                 export=1, area="30,494,750,548", multiline=True)


def choice_detail_run():
    return label(0x53E00A07, font=FOOTER_FONT, align=0, export=1, area="0,0,720,30")


def enchantment_tooltip_footer():
    return label(0x53E00A21, font="0x062eae06", top=True, export=1,
                 area="0,0,240,20", multiline=True)


def choice_list_background():
    root = list_body(0x53E00A20)
    root.set("id", hex_id(1))
    root.find("prop[@name='Area']").set("value", "0,0,710,380")
    return root


def choice_sort_header():
    # Clickable column headers laid over a native table header, with the Grimoire's native sort arrows.
    root = window(0x53E00A10, flags="0x00002013")
    root.set("id", hex_id(1))
    root.find("prop[@name='Area']").set("value", "0,0,710,28")
    controls = []
    for i in range(3):
        controls.append(window(0x53E00A14 + i, image_drawable(SORT_ASCENDING_ARROW, fixed=True, horizontal=2), flags="0x00002003"))
        controls.append(window(0x53E00A18 + i, image_drawable(SORT_DESCENDING_ARROW, fixed=True, horizontal=2), flags="0x00002003"))
        controls.append(sort_button(0x53E00A11 + i))
    children = prop(root, "Children", "0xeec1b00b", "object", count=str(len(controls)))
    children.extend(controls)
    return root


def fairy_needs_cover():
    path = PROJECT / "assets/UI/Needs/FairyNeedsCover.layout.xml"
    root = ET.fromstring(path.read_bytes())
    if root.tag != "graph":
        raise ValueError("Fairy need covers must be a private Layout graph")
    return path.read_bytes()


def settings_dialog():
    # Copy the journal's chrome via the same builders, under our own LAYO key.
    # Do not instantiate any journal page/controller or alter its original resource.
    root = dialog()
    children = root.find("prop[@name='Children']")
    keep = {CLOSE, CANCEL, TITLE, SIM_NAME, OCCULT_RANK}
    chrome = []
    back = []
    for child in list(children):
        ident = int(child.find("prop[@name='ControlID']").get('value'), 0)
        if ident in keep:
            chrome.append(child)
        elif ident in {CONTENT, FRAME_UPPER, FRAME_LOWER_LEFT, FRAME_FOOTER}:
            back.append(child)
    children.clear()
    catalog = file_text(PROJECT, "ArcanaSettingsCatalog")
    category_block = re.search(r'Categories = \{([^}]+)\}', catalog).group(1)
    categories = re.findall(r'"(\w+)"', category_block)
    options = re.findall(r'new ArcanaSetting\("(\w+)"', catalog)
    tabs = [button(0x53E01010+i, tab=True) for i in range(len(categories))]
    rows = []
    row_backgrounds = []
    for i in range(len(options)):
        base = 0x53E01040 + 16*i
        row_backgrounds.append(list_body(base))
        rows += [label(base+1, font=OV_RANK_FONT),
                 label(base+2, font=OV_HEADING_FONT, multiline=True, top=True),
                 label(base+3, font=OV_HEADING_FONT, color=BLUE),
                 checkmark(base+5), cancel_button(base+6),
                 label(base+7, font=OV_HEADING_FONT, align=1), label(base+8, font=OV_HEADING_FONT, align=1)]
    controls = chrome + tabs + [label(0x53E01020, font=OV_HEADING_FONT), button(0x53E01021)] + rows + row_backgrounds + back
    children.set('name', 'Children'); children.set('propid','0xeec1b00b'); children.set('type','object'); children.set('count',str(len(controls)))
    children.extend(controls)
    # Two-line settings header, with the confirmation hint moved to the footer.
    hint = next(c for c in chrome if int(c.find("prop[@name='ControlID']").get('value'),0)==OCCULT_RANK)
    hint.find("prop[@name='TextFont']").set('value',IDENTITY_FONT)
    title = next(c for c in chrome if int(c.find("prop[@name='ControlID']").get('value'),0)==TITLE)
    title.find("prop[@name='TextFont']").set('value',OV_HEADING_FONT)
    subtitle = next(c for c in chrome if int(c.find("prop[@name='ControlID']").get('value'),0)==SIM_NAME)
    subtitle.find("prop[@name='TextFont']").set('value',OV_HEADING_FONT)
    hint.find("prop[@name='HorizontalAlign']").set('value','1')
    for control in tabs + [c for c in controls if int(c.find("prop[@name='ControlID']").get('value'),0)==0x53E01021]:
        control.find("prop[@name='TextFont']").set('value',IDENTITY_FONT)
    return root


def layouts():
    return [(_layout_name("Settings"), encode(settings_dialog())),(_layout_name("FairyNeedsCover"), fairy_needs_cover()),(_layout_name("ChoiceShortNameCell"), encode(choice_short_name_cell())),
            (_layout_name("ChoiceMetadataCell"), encode(choice_metadata_cell())),
            (_layout_name("ChoiceShortDescriptionCell"), encode(choice_short_description_cell())),
            (_layout_name("AbsorbDescriptionCell"), encode(absorb_description_cell())),
            (_layout_name("AbsorbNameCell"), encode(absorb_name_cell())),
            (_layout_name("AbsorbBenefit"), encode(absorb_benefit())),
            (_layout_name("ChoiceDetailRun"), encode(choice_detail_run())),
            (_layout_name("EnchantmentTooltipFooter"), encode(enchantment_tooltip_footer())),
            (_layout_name("ChoiceListBackground"), encode(choice_list_background())),
            (_layout_name("ChoiceSortHeader"), encode(choice_sort_header())),
            (DIALOG, encode(dialog())), (HUD_BUTTON, encode(button(ENTRY, hud=True))),
            (PURCHASE_FLIGHT, encode(purchase_flight())),
            (PERK_TOOLTIP, encode(perk_tooltip()))]
