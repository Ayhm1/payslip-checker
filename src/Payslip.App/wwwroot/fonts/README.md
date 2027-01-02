Two open fonts, cut down to the letters that the app shows, so all three files together weigh 47 KB. The CSS joins them into one family.

| File | From | Why this one |
|---|---|---|
| `arabic.woff2` | Readex Pro 1.205, weights 400 to 700 and the HEXP axis | Its words stayed the easiest to tell apart when they were small and blurred, out of the 35 or so Arabic fonts we tried. HEXP stretches the joins between letters, like a kashida |
| `latin.woff2` | Readex Pro 1.205, weights 400 to 700 | Drawn together with the Arabic |
| `numbers.woff2` | Rubik 2.300, weights 400 to 800: digits, their signs, ₪ and Hebrew | Its digits stayed the easiest to tell apart, and can all have the same width. Readex Pro has no ₪ and no Hebrew |

The license is the SIL Open Font License 1.1, in `LICENSE.txt`.

A letter that is missing here, such as Persian پ, comes from the phone's own font. To add letters, change the script and run it
with Python, after `pip install fonttools brotli`:

```python
import io, re, urllib.parse, urllib.request
from fontTools import subset
from fontTools.ttLib import TTFont
from fontTools.varLib import instancer

def font(file, family, letters, **axes):
    def get(url): return urllib.request.urlopen(urllib.request.Request(url, headers={'User-Agent': 'Mozilla/5.0 AppleWebKit/537.36 Chrome/140.0.0.0 Safari/537.36'})).read()
    css = get(f'https://fonts.googleapis.com/css2?family={family}&text={urllib.parse.quote(letters)}').decode()
    cut, copy = instancer.instantiateVariableFont(TTFont(io.BytesIO(get(re.search(r'url\((.*?)\)', css)[1]))), axes), io.BytesIO()
    cut.flavor = None
    cut.save(copy)
    cut = TTFont(copy)
    tool = subset.Subsetter(subset.Options(layout_features=['*'], hinting=False, name_IDs=[0, 13, 14], drop_tables=['STAT', 'gasp']))
    tool.populate(text=letters)
    tool.subset(cut)
    cut.flavor = 'woff2'
    cut.save(file)

def chars(*ranges): return ''.join(chr(c) for first, last in ranges for c in range(first, last + 1))

font('arabic.woff2', 'Readex+Pro:wght,HEXP@160..700,0..100', '،؛؟\u0670' + chars((0x621, 0x63a), (0x640, 0x652), (0x660, 0x66c)), wght=(400, 400, 700))
# Digits come from Rubik. This 0 is for older browsers, which measure 1ch with it.
font('latin.woff2', 'Readex+Pro:wght@160..700', '0«»·©•‹›“”‘’…–—' + chars((0x20, 0x2a), (0x3b, 0x7e)), wght=(400, 400, 700))
font('numbers.woff2', 'Rubik:wght@300..900', '%×−₪׳״' + chars((0x2b, 0x3a), (0x5d0, 0x5ea)), wght=(400, 400, 800))
```
