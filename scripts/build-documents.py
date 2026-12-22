"""Generate editable coursework and defense documents with python-docx."""
import json
import re
import sys
import textwrap
from pathlib import Path

from docx import Document
from docx.enum.style import WD_STYLE_TYPE
from docx.enum.text import WD_ALIGN_PARAGRAPH, WD_TAB_ALIGNMENT, WD_TAB_LEADER
from docx.oxml import OxmlElement
from docx.oxml.ns import qn
from docx.shared import Cm, Pt, RGBColor

root = Path(__file__).resolve().parents[1]
src = root / "docs" / "coursework"
out = root / "artifacts"
META = json.loads((src / "coursework_metadata.json").read_text(encoding="utf-8"))
TITLE = META["title"]
STUDENT = META["student"]
GROUP = META["group"]
source_lines = (src / "chapters.md").read_text(encoding="utf-8").splitlines()

def field_mark(p, kind):
    node = OxmlElement("w:fldChar")
    node.set(qn("w:fldCharType"),kind)
    p.add_run()._r.append(node)

def field_start(p, command):
    field_mark(p,"begin")
    node = OxmlElement("w:instrText")
    node.set(qn("xml:space"),"preserve")
    node.text = command
    p.add_run()._r.append(node)
    field_mark(p,"separate")

def field(p, command, result):
    field_start(p,command)
    p.add_run(result)
    field_mark(p,"end")

def styles(doc, coursework):
    sec = doc.sections[0]
    sec.page_width, sec.page_height = Cm(21), Cm(29.7)
    sec.left_margin,sec.right_margin = Cm(2.5),Cm(1)
    sec.top_margin,sec.bottom_margin = Cm(2),Cm(2)
    sec.header_distance = Cm(0.7)
    sec.different_first_page_header_footer = coursework
    header = sec.header.paragraphs[0]
    header.alignment = WD_ALIGN_PARAGRAPH.CENTER
    field(header," PAGE ","2")
    doc.core_properties.author = STUDENT
    doc.core_properties.title = TITLE
    doc.core_properties.subject = "Курсовой проект по разработке профессиональных приложений"
    names = {"Normal":14 if coursework else 12, "Heading 1":16,"Heading 2":14,"Heading 3":14,
             "Title":16,"Header":12,"Footer":12,"Caption":12,"Подпись таблицы":12,
             "Формула":14,"Листинг":10,"Библиография":12,"Оглавление проекта":11,"Ячейка":11,
             "Титульный блок":14}
    for name,size in names.items():
        style = doc.styles[name] if name in doc.styles else doc.styles.add_style(name,WD_STYLE_TYPE.PARAGRAPH)
        style.font.name = "Times New Roman" if name != "Листинг" else "Courier New"
        style.font.size,style.font.color.rgb = Pt(size),RGBColor(0,0,0)
        style.font.italic = False
        fonts = style.element.get_or_add_rPr().rFonts
        for key in ("asciiTheme","hAnsiTheme","eastAsiaTheme","cstheme"):
            fonts.attrib.pop(qn("w:"+key),None)
        for key in ("ascii","hAnsi","eastAsia","cs"):
            fonts.set(qn("w:"+key),style.font.name)
        pf = style.paragraph_format
        pf.space_after,pf.space_before = Pt(0),Pt(0)
        pf.line_spacing = 1.5 if coursework else 1.2
        pf.widow_control = True
        if name.startswith("Heading"):
            style.font.bold = True
            pf.space_before,pf.space_after = Pt(8),Pt(4)
            pf.keep_with_next = True
        if name in ("Caption","Формула","Титульный блок"):
            pf.alignment = WD_ALIGN_PARAGRAPH.CENTER
        if name == "Оглавление проекта":
            pf.line_spacing = 1.15
            pf.tab_stops.add_tab_stop(Cm(17.3),WD_TAB_ALIGNMENT.RIGHT,WD_TAB_LEADER.DOTS)
        if name in ("Caption","Подпись таблицы","Библиография","Ячейка","Листинг"):
            pf.line_spacing = 1.15
        if name == "Листинг":
            pf.widow_control = False
            pf.space_after = Pt(0)
        if name == "Подпись таблицы":
            pf.keep_with_next = True
            pf.space_before = Pt(6)
        if name == "Normal":
            pf.alignment = WD_ALIGN_PARAGRAPH.JUSTIFY
            pf.first_line_indent = Cm(1.25) if coursework else Cm(0)
            if not coursework:
                pf.space_after = Pt(5)
    for border in doc.styles["Title"].element.xpath("./w:pPr/w:pBdr/w:bottom"):
        border.set(qn("w:val"),"nil")


def heading(doc,text,level=1,new_page=False):
    p = doc.add_heading(text,level)
    p.paragraph_format.page_break_before = new_page
    return p

def cover(doc):
    def detail(key):
        return META[key] or "_________________________________________"
    institution = META["university"].split(" – ",1)
    labels = [
        "Министерство сельского хозяйства Российской Федерации",
        "Федеральное государственное бюджетное образовательное учреждение высшего образования",
        institution[0] + " –",
        institution[1],
        "Институт " + detail("institute"),
        "Кафедра " + detail("department"),
        "Направление подготовки " + detail("degree_programme"),
    ]
    for index,label in enumerate(labels):
        p = doc.add_paragraph(label,"Титульный блок")
        if index == 4:
            p.paragraph_format.space_before = Pt(16)
    p = doc.add_paragraph("КУРСОВАЯ РАБОТА","Титульный блок")
    p.paragraph_format.space_before = Pt(42)
    p.runs[0].bold = True
    doc.add_paragraph(f"по дисциплине «{META['discipline']}»","Титульный блок")
    p = doc.add_paragraph(TITLE,"Титульный блок")
    p.runs[0].bold = True
    p.paragraph_format.space_before = Pt(12)
    for index,label in enumerate([
        f"Выполнил студент группы {GROUP}",
        STUDENT,
        "Курс " + (META["course"] or "________"),
        "Подпись ___________________",
        "Руководитель " + (META["supervisor"] or "__________________________"),
        "Дата защиты __________________________",
        "Оценка ______________________________",
    ]):
        p = doc.add_paragraph(label,"Титульный блок")
        p.alignment = WD_ALIGN_PARAGRAPH.LEFT
        p.paragraph_format.left_indent = Cm(7.5)
        if index == 0:
            p.paragraph_format.space_before = Pt(33)
    p = doc.add_paragraph(f"{META['city']} {META['year']}","Титульный блок")
    p.paragraph_format.space_before = Pt(48)

def preliminary(doc,page_map,cached_toc):
    cover(doc)
    heading(doc,"Задание на курсовую работу",0,True)
    doc.add_paragraph("Проект задания для согласования с руководителем", "Титульный блок")
    doc.add_paragraph(f"Студент {STUDENT}, группа {GROUP}.")
    doc.add_paragraph(f"Тема работы — «{TITLE}».")
    doc.add_paragraph("Исходные данные включают описания процессов эксплуатации и обслуживания, "
                      "первичные характеристики условного парка и учебную выборку для проверки.")
    doc.add_paragraph("Необходимо провести сравнительный анализ подходов, спроектировать модели данных, "
                      "разработать клиент и API, реализовать регламентное планирование и подтвердить работу на тестовых данных.")
    doc.add_paragraph("Материалы к защите включают пояснительную записку, схемы, презентацию, исходный код и доступную установочную сборку.")
    doc.add_paragraph("Дата выдачи __________   Срок сдачи __________")
    doc.add_paragraph("Руководитель ____________________   Подпись __________")
    doc.add_paragraph("Студент _________________________   Подпись __________")
    heading(doc,"Аннотация",0,True)
    doc.add_paragraph("Курсовая работа посвящена учёту сельскохозяйственной техники и планированию технического обслуживания. "
                      "Связаны реестр парка, журнал эксплуатации, регламенты, работы, ремонт и склад. "
                      "Расчёт использует моточасы, километры, календарный интервал и сезонную дату. "
                      "Приложение хранит данные на устройстве и синхронизирует операции с сервером.")
    doc.add_paragraph("Проект использует C#, .NET MAUI, ASP.NET Core, EF Core, SQLite и PostgreSQL. "
                      "Android-сборка проверена в эмуляторе, сервер протестирован с PostgreSQL. "
                      "Приведены схема базы, варианты использования, расчётный пример и протокол испытаний.")
    doc.add_paragraph("Ключевые слова: машинно-тракторный парк, учёт техники, техническое обслуживание, "
                      "моточасы, регламент, автономная работа, синхронизация.")
    heading(doc,"Обозначения и сокращения",0)
    for term in [
        "АПК — агропромышленный комплекс.", "ТО — техническое обслуживание.", "Мч — моточас.", "СУБД — система управления базами данных.",
        "API — программный интерфейс приложения.", "MVVM — Model–View–ViewModel.", "ORM — объектно-реляционное отображение.",
        "JWT — JSON Web Token.", "UUID — универсальный уникальный идентификатор.", "UML — язык визуального моделирования."
    ]:
        doc.add_paragraph(term)
    heading(doc,"Содержание",0,True)
    toc = [line.split(" ",1) for line in source_lines if re.match(r"^#{1,2} ", line)]
    for index,(marks,title) in enumerate(toc):
        p = doc.add_paragraph(style="Оглавление проекта")
        if marks == "##":
            p.paragraph_format.left_indent = Cm(0.65)
            p.paragraph_format.tab_stops.add_tab_stop(Cm(17.3),WD_TAB_ALIGNMENT.RIGHT,WD_TAB_LEADER.DOTS)
        if index == 0 and cached_toc:
            field_start(p,r' TOC \o "1-2" \h \z \u ')
        p.add_run(f"{title}\t{page_map.get(title,'00')}")
        if index == len(toc)-1 and cached_toc:
            field_mark(p,"end")

def add_link(paragraph,url):
    relationship = paragraph.part.relate_to(url,
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink",is_external=True)
    tag = OxmlElement("w:hyperlink")
    tag.set(qn("r:id"),relationship)
    run = OxmlElement("w:r")
    props = OxmlElement("w:rPr")
    color = OxmlElement("w:color")
    color.set(qn("w:val"),"000000")
    props.append(color)
    run.append(props)
    word = OxmlElement("w:t")
    word.text = url
    run.append(word)
    tag.append(run)
    paragraph._p.append(tag)

def make_table(doc,number,title,data):
    caption = doc.add_paragraph(f"Таблица {number} — {title}","Подпись таблицы")
    caption.paragraph_format.keep_with_next = True
    table = doc.add_table(rows=0,cols=len(data[0]))
    table.style = "Table Grid"
    for index,record in enumerate(data):
        row = table.add_row()
        trpr = row._tr.get_or_add_trPr()
        trpr.append(OxmlElement("w:cantSplit"))
        if index == 0:
            trpr.append(OxmlElement("w:tblHeader"))
        for cell,content in zip(row.cells,record):
            p = cell.paragraphs[0]
            p.style = "Ячейка"
            p.paragraph_format.keep_with_next = index < len(data) - 1
            p.add_run(content).bold = index == 0
            if index == 0:
                fill = OxmlElement("w:shd")
                fill.set(qn("w:fill"),"EBF0E9")
                cell._tc.get_or_add_tcPr().append(fill)
    return table

def add_formula(doc,expression):
    p = doc.add_paragraph(style="Формула")
    math = OxmlElement("m:oMath")
    run = OxmlElement("m:r")
    t = OxmlElement("m:t")
    t.text = expression
    run.append(t)
    math.append(run)
    p._p.append(math)

def article(pagemap, cached=True):
    doc = Document()
    styles(doc,True)
    preliminary(doc,pagemap,cached)
    figures,tables,listings = 0,0,0
    i = 0
    while i < len(source_lines):
        line = source_lines[i].strip()
        i += 1
        if not line:
            continue
        if line.startswith("## "):
            heading(doc,line[3:],2)
        elif line.startswith("# "):
            heading(doc,line[2:],1,True)
        elif line.startswith("!figure") or line.startswith("!shot"):
            kind,name,title = line.split(" ",2)
            pic = out / ("diagrams" if kind == "!figure" else "documentation/screenshots") / name
            if kind == "!figure":
                pic = pic.with_suffix(".png")
            if not pic.is_file():
                continue
            figures += 1
            p = doc.add_paragraph()
            p.alignment = WD_ALIGN_PARAGRAPH.CENTER
            p.paragraph_format.first_line_indent = Cm(0)
            p.paragraph_format.keep_with_next = True
            p.add_run().add_picture(str(pic),width=Cm(15.2 if kind == "!figure" else 7.8))
            doc.add_paragraph(f"Рисунок {figures} — {title}","Caption")
        elif line.startswith("!table"):
            rows = []
            while i < len(source_lines) and source_lines[i] != "!end":
                rows.append(source_lines[i].split("|"))
                i += 1
            i += 1
            tables += 1
            make_table(doc,tables,line[7:],rows)
        elif line.startswith("!listing "):
            _,name,line_range,title = line.split(" ",3)
            first,last = (int(n) for n in line_range.split(":"))
            lines = (root/name).read_text(encoding="utf-8").splitlines()
            block = textwrap.dedent("\n".join(lines[first-1:last])).splitlines()
            if len(block) != last-first+1:
                raise ValueError(f"Incorrect code excerpt {name}:{line_range}")
            listings += 1
            doc.add_paragraph(f"Листинг {listings} — {title} ({Path(name).name})","Подпись таблицы")
            for index,source_line in enumerate(block):
                p=doc.add_paragraph(source_line or " ","Листинг")
                p.paragraph_format.keep_with_next = index < len(block)-1
        elif line.startswith("!formula "):
            add_formula(doc,line[9:])
        elif line == "!sources":
            for j,row in enumerate((src/"sources.tsv").read_text(encoding="utf-8").splitlines(),1):
                title,url = row.split("\t")
                p = doc.add_paragraph(f"{j}. {title} URL ","Библиография")
                add_link(p,url)
                p.add_run(" (дата обращения 16.12.2026).")
        elif line == "!signature":
            doc.add_paragraph("Дата окончания __________________   Подпись __________________")
        else:
            doc.add_paragraph(line)
    target = out/"coursework"/"Курсовая_работа_AgroFleet.docx"
    doc.save(target)

def supporting(name,headline,filename,folder):
    doc = Document()
    styles(doc,False)
    heading(doc,headline)
    doc.add_paragraph(f"AgroFleet. {STUDENT}, {GROUP}.")
    for line in (src/filename).read_text(encoding="utf-8").splitlines():
        if line.startswith("# "):
            heading(doc,line[2:],2)
        elif line:
            doc.add_paragraph(line)
    doc.save(out/folder/name)

if __name__ == "__main__":
    page_map = json.loads(Path(sys.argv[1]).read_text()) if len(sys.argv)>1 else {}
    article(page_map,bool(page_map))
    if (src/"speech.md").exists():
        supporting("Доклад_AgroFleet.docx","Доклад для защиты","speech.md","defense")
        supporting("Вопросы_и_ответы.docx","Вопросы и ответы к защите","questions.md","defense")
        supporting("Руководство_пользователя.docx","Руководство пользователя AgroFleet","user-guide.md","documentation")
