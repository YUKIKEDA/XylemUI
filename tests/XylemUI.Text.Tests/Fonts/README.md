# Test font

`XylemUITestSans.ttf` (in `src/XylemUI.Testing/Fonts/`, which embeds it for the headless tests, design §12.3) is a subset of Noto Sans JP (SIL Open Font License 1.1, `OFL.txt`) for the text tests (design §4.5). It
holds printable ASCII (U+0020–U+007E), the characters of `日本語のテキスト`, the ellipsis (U+2026, for the trimmed text of row
T17), the en dash (U+2013, for a range of dates or times), and `.notdef`; the euro sign (U+20AC) is left out on purpose, so the tests have a character the font lacks. Units per em:
1000.

Made with fontTools 4.61.1 from `NotoSansJP[wght].ttf` of <https://github.com/google/fonts/tree/main/ofl/notosansjp> (SHA-256
`c2f3b4d463500a2ddcd3849cded1fceeb9fd6d1c32e6cbecd568453ba50fc68f`):

```text
python -m fontTools.varLib.instancer "NotoSansJP[wght].ttf" wght=400 -o NotoSansJP-Regular-full.ttf
python -m fontTools.subset NotoSansJP-Regular-full.ttf --unicodes="U+0020-007E" --text="日本語のテキスト" \
    --layout-features='*' --no-hinting --desubroutinize --output-file=without-ellipsis.ttf
python -m fontTools.subset NotoSansJP-Regular-full.ttf --unicodes="U+0020-007E,U+2026" --text="日本語のテキスト" \
    --layout-features='*' --no-hinting --desubroutinize --output-file=with-ellipsis.ttf
python last.py without-ellipsis.ttf with-ellipsis.ttf with-both.ttf
python -I endash.py with-both.ttf XylemUITestSans.ttf
```

The ellipsis came after the first two commands, so the font first had no U+2026. Subsetting with it puts its glyph at 96 and two
forms it substitutes (vertical ones, through `vert` and `aalt`) among the others, which moves every glyph id from 96 on. `last.py`
moves the glyphs the font without the ellipsis lacks to the end, so the ids of every other glyph stay as the tests read them:
the ellipsis is glyph 472 (advance 1000, the same as `.notdef`), and its two forms 473 and 474. Every glyph 0 to 471 has the
outline and the advances it had, and the GSUB and GPOS tables differ only by the lookups and classes of the three new glyphs.

```python
import hashlib
import sys

from fontTools.ttLib import TTFont

without, with_, out = sys.argv[1:4]
old, font = TTFont(without), TTFont(with_)


def key(f, name):
    glyf = f["glyf"]
    glyph = glyf[name]
    data = glyph.compile(glyf) if glyph.numberOfContours else b""
    return hashlib.md5(data).hexdigest(), f["hmtx"][name], f["vmtx"][name]


known = {key(old, name) for name in old.getGlyphOrder()}
order = font.getGlyphOrder()
added = [name for name in order if key(font, name) not in known]
for tag in font.keys():
    if tag != "GlyphOrder":
        font[tag]  # read every table by glyph name before the ids change
font.setGlyphOrder([name for name in order if name not in added] + added)
font.save(out)
```

The en dash came last: a golden of a range of dates showed `.notdef`'s blank in its place. `endash.py` draws it from the font itself,
as the hyphen's rectangle made as wide as 536 units leave with the hyphen's own side bearing. It is glyph 475, and no other glyph,
advance, or layout table changes.

```python
import sys

from fontTools.pens.ttGlyphPen import TTGlyphPen
from fontTools.ttLib import TTFont

font = TTFont(sys.argv[1], recalcTimestamp=False)
hyphen = font["glyf"]["hyphen"]
left, bottom, top, advance = hyphen.xMin, hyphen.yMin, hyphen.yMax, 536
pen = TTGlyphPen(None)
pen.moveTo((left, bottom))
for point in ((left, top), (advance - left, top), (advance - left, bottom)):
    pen.lineTo(point)
pen.closePath()
for tag in font.keys():
    if tag != "GlyphOrder":
        font[tag]  # read every table by glyph name before the glyph is added
font.setGlyphOrder([*font.getGlyphOrder(), "endash"])
font["glyf"].glyphs["endash"] = pen.glyph()
font["hmtx"]["endash"] = (advance, left)
font["vmtx"]["endash"] = font["vmtx"]["hyphen"]
for table in font["cmap"].tables:
    if table.isUnicode():
        table.cmap[0x2013] = "endash"
font.save(sys.argv[2])
```

The expected glyph ids and advances in the tests were read from this file with fontTools (`TTFont.getGlyphID`, `hmtx`), not with
HarfBuzz, so they are an independent reference.

## Devanagari test font

`XylemUITestDevanagari.ttf` is a subset of Noto Sans Devanagari (SIL Open Font License 1.1, "Copyright 2022 The Noto Project Authors
(https://github.com/notofonts/devanagari)", no reserved font name) for the tests of the split by script (design §4.1, step D): printable
ASCII and the characters of `हिन्दी`, so one font draws both scripts. Units per em: 1000. Made with fontTools 4.61.1 from
`NotoSansDevanagari[wdth,wght].ttf` of <https://github.com/google/fonts/tree/d50d12f1/ofl/notosansdevanagari> (641,944 bytes):

```python
import sys

from fontTools import subset
from fontTools.ttLib import TTFont
from fontTools.varLib import instancer

font = instancer.instantiateVariableFont(TTFont(sys.argv[1]), {"wght": 400, "wdth": 100})
options = subset.Options()
options.layout_features = ["*"]
options.hinting = False
options.notdef_outline = True
subsetter = subset.Subsetter(options)
subsetter.populate(unicodes=list(range(0x20, 0x7F)), text="हिन्दी")
subsetter.subset(font)
for name in font["name"].names:
    if name.nameID in (1, 3, 4, 6, 16):
        name.string = "XylemUITestDevanagari" if name.nameID == 6 else "XylemUI Test Devanagari"
font.save(sys.argv[2])
```

The glyph ids the test expects were read from its `cmap` and `GSUB` with fontTools, not with HarfBuzz.

## Hebrew and Arabic test fonts

`XylemUITestHebrew.ttf` and `XylemUITestArabic.ttf` are subsets of Noto Sans Hebrew (SIL Open Font License 1.1, "Copyright 2024 The Noto
Project Authors (https://github.com/notofonts/hebrew)", no reserved font name) and Noto Sans Arabic (SIL Open Font License 1.1,
"Copyright 2022 The Noto Project Authors (https://github.com/notofonts/arabic)", no reserved font name), for the tests of text that runs
right to left (row P03a, design §4.2). Each holds printable ASCII too, so one font draws a text of both directions. Units per em: 1000.
Made with fontTools 4.61.1 from `NotoSansHebrew[wdth,wght].ttf` (112,640 bytes) and `NotoSansArabic[wdth,wght].ttf` (844,676 bytes) of
<https://github.com/google/fonts/tree/d50d12f1/ofl>, by the script of the Devanagari font above with the names `Hebrew` and `Arabic`, the
time of the source kept (`TTFont(sys.argv[1], recalcTimestamp=False)`), and these characters:

- Hebrew: U+05B8, U+05D0 to U+05D2, U+05D5, U+05DC, U+05DD, U+05E2, U+05E9, U+2026.
- Arabic: U+060C, U+061F, U+0627, U+0628, U+062D, U+0631, U+0633, U+0639, U+0640, U+0644, U+0645, U+064E, U+0651, U+0661 to U+0663,
  U+2026.

SHA-256 of the results: `48b33def2f13a1252061e8e3644b8e68adf1a51d4defe70971754d32793dc921` (Hebrew) and
`9509c9f0db582264aff477b9c66efcf112bd1036554ffdf24e94a962487397d5` (Arabic).

## Color test font

`XylemUITestColor.ttf` is `XylemUITestSans.ttf` (with the ellipsis, before the en dash) with a COLRv0 table and a palette, for the tests of color glyphs (roadmap row
T6): "H" (glyph 41) is two layers, "H" in the text's color (palette index 0xFFFF) and "I" in red (palette entry 0); "O" (glyph 48)
is one layer, "O" in blue (palette entry 1). Made with fontTools 4.61.1:

```python
from fontTools.ttLib import TTFont
from fontTools.colorLib.builder import buildCOLR, buildCPAL
font = TTFont("XylemUITestSans.ttf")
font["COLR"] = buildCOLR({"H": [("H", 0xFFFF), ("I", 0)], "O": [("O", 1)]}, version=0)
font["CPAL"] = buildCPAL([[(1.0, 0.0, 0.0, 1.0), (0.0, 0.0, 1.0, 1.0)]])
font.save("XylemUITestColor.ttf")
```

## Bitmap test font

`XylemUITestBitmap.ttf` is `XylemUITestSans.ttf` as it was before the ellipsis (472 glyphs) with an `sbix` table of PNG bitmaps, for the tests of bitmap color glyphs (roadmap
row T9): strikes of 20 and 64 ppem; "H" (glyph 41) red at 20 and green at 64; "O" (glyph 48) blue at 20 and yellow at 64, with its
outline removed; "I" (glyph 42) a PNG cut after 40 bytes, so broken. Each picture is a square of 0.8 em with a transparent border
of one pixel, its left edge 1 pixel right of the pen and its bottom on the baseline. DirectWrite returns the smallest strike at
least the size asked for, else the largest. Made with fontTools 4.61.1 and Python 3.10's `zlib`:

```python
import struct
import zlib

from fontTools.ttLib import TTFont, newTable
from fontTools.ttLib.tables._g_l_y_f import Glyph
from fontTools.ttLib.tables.sbixGlyph import Glyph as SbixGlyph
from fontTools.ttLib.tables.sbixStrike import Strike


def png(side, rgba):
    # A square of one color with a transparent border of one pixel, as an 8-bit RGBA PNG.
    rows = b""
    for y in range(side):
        row = b"\x00"
        for x in range(side):
            edge = x in (0, side - 1) or y in (0, side - 1)
            row += bytes((0, 0, 0, 0)) if edge else bytes(rgba)
        rows += row

    def chunk(kind, body):
        return struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body))

    header = struct.pack(">IIBBBBB", side, side, 8, 6, 0, 0, 0)
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header) + chunk(b"IDAT", zlib.compress(rows, 9)) + chunk(b"IEND", b"")


font = TTFont("XylemUITestSans.ttf")
font["glyf"]["O"] = Glyph()  # "O" keeps no outline: only its bitmaps draw it
sbix = newTable("sbix")
for ppem, h, o in ((20, (255, 0, 0, 255), (0, 0, 255, 255)), (64, (0, 255, 0, 255), (255, 255, 0, 255))):
    strike = Strike(ppem=ppem, resolution=72)
    side = round(ppem * 0.8)
    for name, data in (("H", png(side, h)), ("O", png(side, o)), ("I", png(side, (0, 0, 0, 255))[:40])):
        strike.glyphs[name] = SbixGlyph(glyphName=name, graphicType="png ", imageData=data, originOffsetX=1, originOffsetY=0)
    sbix.strikes[ppem] = strike
font["sbix"] = sbix
font.save("XylemUITestBitmap.ttf")
```

## App font test fonts

`XylemUITestApp-Regular.ttf`, `XylemUITestApp-Bold.ttf`, `XylemUITestGabriola.ttf`, and `XylemUITestLate.ttf` are the bundled fallback font
(`src/XylemUI.Text/Fonts/XylemUIFallback.ttf`, a Noto Sans subset under the SIL Open Font License 1.1 with no Reserved Font Name,
SHA-256 `2db795c76ed04434a8ce06c12f7f739f0806f22ea7962fd99bfdd6ff515451a7`) with its names and weight changed and its `STAT` table removed, for the tests of
app fonts (design §4.5, "App fonts", roadmap row IC1). The first two are one family, "XylemUI Test App", at weights 400 and 700;
the third takes the family name of a font Windows has, "Gabriola", to show that a registered font comes before the OS's family of
the same name; the fourth, "XylemUI Test Late", is registered by one test alone, so that it measures a text before its family is
registered. `XylemUITestCollection.ttc` holds two faces of "XylemUI Test Collection", at 400 and 700. Each holds printable ASCII (U+0020–U+007E) and `.notdef` only, so a Japanese character is one they lack. Made with
fontTools 4.61.1 (`python make.py XylemUIFallback.ttf <out>`):

```python
import sys
from fontTools.ttLib import TTFont

src, out = sys.argv[1], sys.argv[2]

def make(family, subfamily, weight, bold, path):
    font = TTFont(src)
    name = font["name"]
    full = family if subfamily == "Regular" else f"{family} {subfamily}"
    for record in list(name.names):
        if record.nameID in (16, 17, 21, 22):
            name.removeNames(nameID=record.nameID)
    for nid, value in ((1, family), (2, subfamily), (3, f"{full};test"), (4, full), (6, full.replace(" ", "-"))):
        name.setName(value, nid, 3, 1, 0x409)
        name.setName(value, nid, 1, 0, 0)
    os2 = font["OS/2"]
    os2.usWeightClass = weight
    os2.fsSelection = (os2.fsSelection & ~0b1100001) | (0b100000 if bold else 0b1000000)
    font["head"].macStyle = 1 if bold else 0
    # DirectWrite reads the weight from STAT before OS/2, and the source's STAT says 400.
    del font["STAT"]
    font.save(path)

make("XylemUI Test App", "Regular", 400, False, f"{out}/XylemUITestApp-Regular.ttf")
make("XylemUI Test App", "Bold", 700, True, f"{out}/XylemUITestApp-Bold.ttf")
make("Gabriola", "Regular", 400, False, f"{out}/XylemUITestGabriola.ttf")
make("XylemUI Test Late", "Regular", 400, False, f"{out}/XylemUITestLate.ttf")

# A collection of two faces, one family at 400 and 700.
from fontTools.ttLib import TTCollection
make("XylemUI Test Collection", "Regular", 400, False, f"{out}/collection-regular.tmp.ttf")
make("XylemUI Test Collection", "Bold", 700, True, f"{out}/collection-bold.tmp.ttf")
collection = TTCollection()
collection.fonts = [TTFont(f"{out}/collection-regular.tmp.ttf"), TTFont(f"{out}/collection-bold.tmp.ttf")]
collection.save(f"{out}/XylemUITestCollection.ttc")
import os
os.remove(f"{out}/collection-regular.tmp.ttf")
os.remove(f"{out}/collection-bold.tmp.ttf")
```

## Emoji app font

`XylemUITestEmoji.ttf` is a font of an app made for emoji, "XylemUI Test Emoji" (design §4.5, "The font of an emoji"): the bundled
fallback font (as above) with two of its glyphs only, "O" as U+1F600 and "H" as U+2764, and no letters. Made with fontTools 4.61.1
(`python make_emoji.py XylemUIFallback.ttf <out>`):

```python
import sys
from fontTools.subset import Options, Subsetter
from fontTools.ttLib import TTFont
from fontTools.ttLib.tables._c_m_a_p import CmapSubtable

src, out = sys.argv[1], sys.argv[2]
font = TTFont(src, recalcTimestamp=False)
subsetter = Subsetter(Options(notdef_outline=True, layout_features=[]))
subsetter.populate(unicodes=[ord("O"), ord("H")])
subsetter.subset(font)
glyphs = font.getBestCmap()
table = CmapSubtable.newSubtable(12)
table.platformID, table.platEncID, table.language = 3, 10, 0
table.cmap = {0x1F600: glyphs[ord("O")], 0x2764: glyphs[ord("H")]}
font["cmap"].tables = [table]
family = "XylemUI Test Emoji"
name = font["name"]
name.names = []
for nid, value in ((1, family), (2, "Regular"), (3, f"{family};test"), (4, family), (6, family.replace(" ", "-"))):
    name.setName(value, nid, 3, 1, 0x409)
if "STAT" in font:
    del font["STAT"]
font.save(f"{out}/XylemUITestEmoji.ttf")
```

## Icon test font

`XylemUITestIcons.ttf` holds four shapes of our own at U+E700 to U+E703 (a square, a triangle, a diamond, and a bar) and no letter, for
the tests of the font picker (design §13.1, "フォントの選択（FontPicker）", roadmap row B2b): a font of icons alone, whose name is not
drawn in it. Made with fontTools 4.61.1 (`python make.py XylemUITestIcons.ttf`):

```python
import sys

from fontTools.fontBuilder import FontBuilder
from fontTools.pens.ttGlyphPen import TTGlyphPen

FAMILY = "XylemUI Test Icons"
SHAPES = {
    0xE700: ("square", [(100, 0), (100, 800), (900, 800), (900, 0)]),
    0xE701: ("triangle", [(100, 0), (500, 800), (900, 0)]),
    0xE702: ("diamond", [(100, 400), (500, 800), (900, 400), (500, 0)]),
    0xE703: ("bar", [(100, 300), (100, 500), (900, 500), (900, 300)]),
}

def draw(points):
    pen = TTGlyphPen(None)
    pen.moveTo(points[0])
    for point in points[1:]:
        pen.lineTo(point)
    pen.closePath()
    return pen.glyph()

glyphs = {".notdef": TTGlyphPen(None).glyph()} | {name: draw(points) for name, points in SHAPES.values()}
font = FontBuilder(1000, isTTF=True)
font.setupGlyphOrder(list(glyphs))
font.setupCharacterMap({code: name for code, (name, _) in SHAPES.items()})
font.setupGlyf(glyphs)
font.setupHorizontalMetrics({name: (1000, 100 if name != ".notdef" else 0) for name in glyphs})
font.setupHorizontalHeader(ascent=900, descent=-100)
font.setupNameTable({"familyName": FAMILY, "styleName": "Regular"})
font.setupOS2(sTypoAscender=900, sTypoDescender=-100, usWinAscent=900, usWinDescent=100)
font.setupPost()
font.updateHead(created=0, modified=0)
font.font.recalcTimestamp = False
font.save(sys.argv[1])
```

## Punctuation test font

`XylemUITestPunct.ttf` is a subset of Noto Sans JP (SIL Open Font License 1.1, `OFL.txt`) for the spacing of Japanese
punctuation (row T22, design §4.14): full-width brackets, the ideographic comma and full stop, the middle dot, the full-width
colon and semicolon, and the quotation marks, with the OpenType `halt` feature that trims them. It holds printable ASCII
(U+0020–U+007E) and the characters of the `--text` below. Units per em: 1000. Every full-width punctuation mark is 1000 units
wide; the quotation marks are proportional (474), so they are the narrow kind of design §4.14. GPOS has `halt`, `kern`, `palt`,
`vhal`, `vkrn`, and `vpal`; there is no `chws`.

Made with fontTools 4.61.1 from the same `NotoSansJP[wght].ttf` as the test font above (SHA-256
`c2f3b4d463500a2ddcd3849cded1fceeb9fd6d1c32e6cbecd568453ba50fc68f`):

```text
python -m fontTools.varLib.instancer "NotoSansJP[wght].ttf" wght=400 -o NotoSansJP-Regular-full.ttf
python -m fontTools.subset NotoSansJP-Regular-full.ttf --unicodes="U+0020-007E" \
    --text="「」『』（）［］【】〔〕〈〉《》、。，．・：；“”‘’日本語のテキスト東京首都とうきょはで動ます" \
    --layout-features='*' --no-hinting --desubroutinize --output-file=XylemUITestPunct.ttf
```

SHA-256 of the result: `30c0465c92ac35c4d9b34a1eae31478358664c66fdb6ec220344ac49ea8e7b04`.

## Vertical test font

`XylemUITestVertical.ttf` is the punctuation test font above with two tables for vertical text (row P03c2, design §4.16): a
`VORG` table, which puts the vertical origin of every glyph at 880 and that of 日 at 950, and a `vrtr` feature, which turns A
(glyph 34) into B (glyph 35). No other table changes: the glyphs, their metrics, `vert`, and `vhal` are the punctuation test font's.
Made with fontTools 4.61.1 from `XylemUITestPunct.ttf` (the SHA-256 above), with `python -I vertical.py XylemUITestPunct.ttf
XylemUITestVertical.ttf`:

```python
import sys
from fontTools.ttLib import TTFont, newTable
from fontTools.ttLib.tables import otTables as ot

font = TTFont(sys.argv[1], recalcTimestamp=False)

# VORG: every glyph's vertical origin at 880, and 日's at 950.
vorg = newTable("VORG")
vorg.majorVersion, vorg.minorVersion = 1, 0
vorg.defaultVertOriginY = 880
vorg.VOriginRecords = {"uni65E5": 950}
vorg.numVertOriginYMetrics = 1
font["VORG"] = vorg

# vrtr: A becomes B, in a lookup and a feature of its own added to every script and language.
gsub = font["GSUB"].table
lookup = ot.Lookup()
lookup.LookupType, lookup.LookupFlag = 1, 0
subst = ot.SingleSubst()
subst.mapping = {"A": "B"}
lookup.SubTable = [subst]
lookup.SubTableCount = 1
gsub.LookupList.Lookup.append(lookup)
gsub.LookupList.LookupCount = len(gsub.LookupList.Lookup)
record = ot.FeatureRecord()
record.FeatureTag = "vrtr"
record.Feature = ot.Feature()
record.Feature.LookupListIndex = [gsub.LookupList.LookupCount - 1]
record.Feature.LookupCount = 1
gsub.FeatureList.FeatureRecord.append(record)
gsub.FeatureList.FeatureCount = len(gsub.FeatureList.FeatureRecord)
index = gsub.FeatureList.FeatureCount - 1
for script in gsub.ScriptList.ScriptRecord:
    systems = [script.Script.DefaultLangSys] + [r.LangSys for r in script.Script.LangSysRecord]
    for system in systems:
        if system is not None:
            system.FeatureIndex.append(index)
            system.FeatureCount = len(system.FeatureIndex)
font.save(sys.argv[2])
```

SHA-256 of the result: `25421d4ce57e21c0048ff7a85cb29551ad8fbc7b85a261e3ee8e32c704354b95`.
