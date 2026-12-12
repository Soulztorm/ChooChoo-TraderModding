# Renders MOD_PAGE.md to preview.html (Forge-ish dark look) with the shots embedded. No deps.
import html, os, re

here = os.path.dirname(os.path.abspath(__file__))
src = open(os.path.join(here, "MOD_PAGE.md"), encoding="utf-8").read().splitlines()


def inline(t):
    t = html.escape(t, quote=False)
    t = re.sub(r"\[(shots/[\w./-]+\.png)\]", r'<img src="\1" title="\1">', t)
    t = re.sub(r"\[KEEP old image\]", '<span class="keep">old image stays here</span>', t)
    t = re.sub(r"\*\*(.+?)\*\*", r"<b>\1</b>", t)
    t = re.sub(r"`(.+?)`", r"<code>\1</code>", t)
    return t


out, in_list = [], False
for line in src:
    s = line.strip()
    if in_list and not s.startswith("- "):
        out.append("</ul>"); in_list = False
    if not s:
        continue
    if s == "---":
        out.append("<hr>")
    elif s.startswith("#"):
        n = len(s) - len(s.lstrip("#"))
        out.append(f"<h{n}>{inline(s[n:].strip())}</h{n}>")
    elif s.startswith("- "):
        if not in_list:
            out.append("<ul>"); in_list = True
        out.append(f"<li>{inline(s[2:])}</li>")
    else:
        out.append(f"<p>{inline(s)}</p>")
if in_list:
    out.append("</ul>")

page = f"""<!doctype html><meta charset="utf-8"><title>Mod page preview</title>
<style>
body{{background:#0b0d10;color:#d6d9dd;font:15px/1.6 system-ui,Segoe UI,sans-serif;margin:0}}
main{{max-width:860px;margin:30px auto;background:#14171c;padding:24px 34px;border-radius:10px}}
h1{{font-size:20px;color:#8a919a}} h2{{font-size:24px;color:#fff}} h3{{font-size:20px;color:#fff;margin-top:28px}}
p{{margin:10px 0}} b{{color:#fff}} hr{{border:0;border-top:1px solid #2a2f37;margin:26px 0}}
img{{max-width:100%;display:inline-block;vertical-align:top;margin:6px 6px 6px 0;border-radius:4px}}
code{{background:#22262d;padding:1px 5px;border-radius:3px}}
.keep{{display:inline-block;border:1px dashed #555;color:#888;padding:6px 12px;border-radius:4px;font-size:13px}}
</style><main>{''.join(out)}</main>"""
open(os.path.join(here, "preview.html"), "w", encoding="utf-8").write(page)
print(os.path.join(here, "preview.html"))
