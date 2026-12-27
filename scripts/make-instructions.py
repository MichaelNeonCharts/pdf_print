"""Makes docs/instructions.html from docs/instructions.md, with the pictures inside the file.

Run it after changing the text or the pictures: python scripts/make-instructions.py
Handles only what the page uses: headings, paragraphs, lists, pictures, bold, italics and code.
"""
import base64
import html
import re
from pathlib import Path

DOCS = Path(__file__).resolve().parent.parent / "docs"

STYLE = """
body { font: 16px/1.55 "Segoe UI", sans-serif; color: #222; background: #fff; max-width: 46rem; margin: 2rem auto; padding: 0 1.25rem 2rem; }
h1 { font-size: 1.8rem; color: #2b5797; margin-bottom: .5rem; }
h2 { font-size: 1.25rem; color: #2b5797; margin: 2rem 0 .5rem; border-top: 1px solid #ddd; padding-top: 1.25rem; }
p, ol, ul { margin: .6rem 0; }
li { margin: .25rem 0; }
img { display: block; max-width: 100%; margin: 1rem 0; border: 1px solid #bbb; }
code { font-family: Consolas, monospace; background: #f0f0f0; padding: .1rem .3rem; }
@media print { body { font-size: 11pt; margin: 0; max-width: none; } h2 { break-after: avoid; } img { max-height: 9cm; } }
"""


def inline(text: str) -> str:
    out = html.escape(text, quote=False)
    out = re.sub(r"`(.+?)`", r"<code>\1</code>", out)
    out = re.sub(r"\*\*(.+?)\*\*", r"<strong>\1</strong>", out)
    return re.sub(r"\*(.+?)\*", r"<em>\1</em>", out)


def block(lines: list[str]) -> str:
    first = lines[0]
    if m := re.fullmatch(r"!\[(.+)\]\((.+)\)", first):
        data = base64.b64encode((DOCS / m[2]).read_bytes()).decode()
        return f'<img alt="{html.escape(m[1])}" src="data:image/png;base64,{data}">'
    if m := re.match(r"(#+) (.+)", first):
        return f"<h{len(m[1])}>{inline(m[2])}</h{len(m[1])}>"
    for mark, tag in ((r"\d+\. ", "ol"), ("- ", "ul")):
        if re.match(mark, first):
            items = "\n".join(f"<li>{inline(re.sub('^' + mark, '', line))}</li>" for line in lines)
            return f"<{tag}>\n{items}\n</{tag}>"
    return f"<p>{inline(' '.join(lines))}</p>"


text = (DOCS / "instructions.md").read_text(encoding="utf-8")
body = "\n".join(block(b.split("\n")) for b in re.split(r"\n{2,}", text.strip()))
page = f"""<!DOCTYPE html>
<html lang="en-GB">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>PDF View/Print: instructions</title>
<style>{STYLE}</style>
</head>
<body>
{body}
</body>
</html>
"""
(DOCS / "instructions.html").write_text(page, encoding="utf-8", newline="\n")
print(f"docs/instructions.html: {len(page) // 1024} KB")
