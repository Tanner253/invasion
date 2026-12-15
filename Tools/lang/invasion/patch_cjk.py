#!/usr/bin/env python3
"""Adds to the cut CJK fonts (HordeCJK-SC/JP/KR.ttf) the characters the tables use that they lack.

    python Tools/lang/invasion/patch_cjk.py <NotoSansCJK-Bold.ttc>

Tools/lang/subset.py remakes the cuts from the Google Fonts variable files; this one is for when those are not at
hand: it takes each missing character's outline from Noto Sans CJK Bold (the same design at the same weight, also
SIL Open Font License), turns its cubic curves into quadratic ones and appends it to the cut, in
Assets/Resources/Fonts and Tools/web/page alike. Characters the cut has already keep their outlines.
"""
import json
import os
import sys

from fontTools.pens.cu2quPen import Cu2QuPen
from fontTools.pens.ttGlyphPen import TTGlyphPen
from fontTools.ttLib import TTCollection, TTFont

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..', '..'))
FACES = {'zh': ('SC', 'Noto Sans CJK SC Bold'), 'ja': ('JP', 'Noto Sans CJK JP Bold'), 'ko': ('KR', 'Noto Sans CJK KR Bold')}


def used(code):
    s = set()
    for p in ('Assets/Resources/Lang/%s.json' % code, 'Tools/lang/page/%s.json' % code):
        for v in json.load(open(os.path.join(ROOT, p), encoding='utf-8')).values():
            for t in (v if isinstance(v, list) else [v]):
                s |= set(t)
    return s


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    if len(sys.argv) < 2:
        print(__doc__)
        return 1
    ttc = TTCollection(sys.argv[1])
    by_name = {f['name'].getDebugName(4): f for f in ttc.fonts}
    for code, (tag, face) in FACES.items():
        src = by_name[face]
        scmap = src.getBestCmap()
        sgs = src.getGlyphSet()
        for where in ('Assets/Resources/Fonts', 'Tools/web/page'):
            p = os.path.join(ROOT, where, 'HordeCJK-%s.ttf' % tag)
            font = TTFont(p)
            cmap = font.getBestCmap()
            miss = sorted(c for c in used(code) if ord(c) > 0x2000 and ord(c) not in cmap and ord(c) in scmap)
            if not miss:
                print(p, 'complete')
                continue
            order = list(font.getGlyphOrder())
            glyf, hmtx = font['glyf'], font['hmtx']
            vmtx = font['vmtx'] if 'vmtx' in font else None
            for c in miss:
                name = 'uni%04X' % ord(c)
                sname = scmap[ord(c)]
                pen = TTGlyphPen(None)
                sgs[sname].draw(Cu2QuPen(pen, 1.0, reverse_direction=True))
                g = pen.glyph()
                g.recalcBounds(glyf)
                glyf[name] = g
                if name not in order:
                    order.append(name)
                hmtx[name] = (src['hmtx'][sname][0], g.xMin if hasattr(g, 'xMin') else 0)
                if vmtx is not None:
                    vmtx[name] = src['vmtx'][sname]
                for t in font['cmap'].tables:
                    if t.isUnicode():
                        t.cmap[ord(c)] = name
            font.setGlyphOrder(order)
            glyf.glyphOrder = order
            font.save(p + '.tmp')
            font.close()
            os.replace(p + '.tmp', p)
            print(p, '+%d' % len(miss), ''.join(miss))
    return 0


if __name__ == '__main__':
    sys.exit(main())
