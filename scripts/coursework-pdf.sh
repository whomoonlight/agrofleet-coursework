#!/bin/sh
# Requires the host's bundled python-docx, pypdfium2 and LibreOffice.
set -eu
project=$(CDPATH= cd -- "$(dirname -- "$0")/.." && pwd)
cd "$project"
build_dir=$(mktemp -d)
trap 'rm -rf "$build_dir"' EXIT
: "${AGRO_PYTHON:=python3}"
: "${AGRO_SOFFICE:=soffice}"
profile="file://$build_dir/lo"
mkdir -p "$build_dir/pdf"
"$AGRO_PYTHON" scripts/build-documents.py
"$AGRO_SOFFICE" "-env:UserInstallation=$profile" --headless --convert-to pdf \
  --outdir "$build_dir/pdf" artifacts/coursework/Курсовая_работа_AgroFleet.docx
"$AGRO_PYTHON" - "$build_dir" <<'PY'
import json,re,sys
from pathlib import Path
import pypdfium2 as pdf
work=Path(sys.argv[1])
doc=pdf.PdfDocument(work/"pdf/Курсовая_работа_AgroFleet.pdf")
pages=[' '.join(page.get_textpage().get_text_range().split()) for page in doc]
titles=[line.split(' ',1)[1] for line in Path('docs/coursework/chapters.md').read_text().splitlines() if re.match(r'^#{1,2} ',line)]
toc={}
for title in titles:
    matches=[i for i,page in enumerate(pages[4:],5) if title in page]
    if not matches: raise RuntimeError(f"No rendered heading {title}")
    toc[title]=matches[0]
(work/"toc.json").write_text(json.dumps(toc,ensure_ascii=False))
PY
"$AGRO_PYTHON" scripts/build-documents.py "$build_dir/toc.json"
"$AGRO_SOFFICE" "-env:UserInstallation=$profile" --headless --convert-to pdf --outdir "$build_dir/pdf" \
  artifacts/coursework/Курсовая_работа_AgroFleet.docx \
  artifacts/documentation/Руководство_пользователя.docx \
  artifacts/defense/Доклад_AgroFleet.docx artifacts/defense/Вопросы_и_ответы.docx
"$AGRO_PYTHON" - "$build_dir" <<'PY'
import json,sys
from pathlib import Path
import pypdfium2 as pdf
work=Path(sys.argv[1])
doc=pdf.PdfDocument(work/"pdf/Курсовая_работа_AgroFleet.pdf")
pages=[' '.join(page.get_textpage().get_text_range().split()) for page in doc]
assert all(pages)
toc=json.loads((work/"toc.json").read_text())
for title,n in toc.items():
    assert title in pages[3] and title in pages[n-1], (title,n)
    start=pages[3].index(title)+len(title)
    following=pages[3][start:].lstrip(" .")
    assert following.split()[0]==str(n),(title,n,following[:16])
print(f"Курсовая работа: {len(pages)} страниц, сверено {len(toc)} строк оглавления.")
PY
cp "$build_dir/pdf/Курсовая_работа_AgroFleet.pdf" artifacts/coursework/
cp "$build_dir/pdf/Руководство_пользователя.pdf" artifacts/documentation/
if [ -n "${AGRO_QA_DIR:-}" ]; then
    mkdir -p "$AGRO_QA_DIR"
    cp "$build_dir/pdf/"*.pdf "$AGRO_QA_DIR/"
fi
