from pathlib import Path
from xml.sax.saxutils import escape
from docx import Document
from docx.oxml.ns import qn
from reportlab.lib import colors
from reportlab.lib.enums import TA_CENTER, TA_LEFT, TA_RIGHT
from reportlab.lib.pagesizes import letter
from reportlab.lib.styles import ParagraphStyle, getSampleStyleSheet
from reportlab.lib.units import inch
from reportlab.platypus import SimpleDocTemplate, Paragraph, Spacer, PageBreak, Table, TableStyle, Image, KeepTogether

ROOT=Path(__file__).resolve().parents[1]
SRC=ROOT/'outputs'/'Columbary_Management_System_Admin_and_Secretary_Manual_v2.docx'
OUT=ROOT/'outputs'/'Columbary_Management_System_Admin_and_Secretary_Manual_v2.pdf'
ICON=ROOT/'src'/'Columbary.Desktop'/'Assets'/'main-app-icon.png'
NAVY=colors.HexColor('#17324D'); BLUE=colors.HexColor('#2E5E87'); GOLD=colors.HexColor('#D5A93B')
INK=colors.HexColor('#243746'); MUTED=colors.HexColor('#667684'); LINE=colors.HexColor('#CBD7E1')

styles=getSampleStyleSheet()
body=ParagraphStyle('Body',fontName='Helvetica',fontSize=9.2,leading=11.2,textColor=INK,spaceAfter=4)
bullet=ParagraphStyle('Bullet',parent=body,leftIndent=16,firstLineIndent=-9,bulletIndent=3,spaceAfter=3)

def rgb(run, default='#243746'):
    c=run.font.color.rgb
    return '#'+str(c) if c else default

def para_html(p):
    parts=[]
    for r in p.runs:
        txt=escape(r.text).replace('\n','<br/>')
        if not txt: continue
        if r.bold: txt='<b>'+txt+'</b>'
        if r.italic: txt='<i>'+txt+'</i>'
        col=rgb(r)
        size=r.font.size.pt if r.font.size else None
        attrs=[]
        if col: attrs.append(f'color="{col}"')
        if size: attrs.append(f'size="{size}"')
        if attrs: txt='<font '+' '.join(attrs)+'>'+txt+'</font>'
        parts.append(txt)
    return ''.join(parts) or escape(p.text)

def has_page_break(p):
    return bool(p._p.xpath('.//w:br[@w:type="page"]'))

def pflow(p):
    if has_page_break(p): return PageBreak()
    if not p.text.strip():
        if p._p.xpath('.//w:drawing') and ICON.exists(): return Image(str(ICON),width=1.25*inch,height=1.25*inch,hAlign='CENTER')
        return Spacer(1,3)
    style_name=p.style.name if p.style else ''
    align={0:TA_LEFT,1:TA_CENTER,2:TA_RIGHT}.get(p.alignment,TA_LEFT)
    size=max([r.font.size.pt for r in p.runs if r.font.size] or [9.2])
    col=rgb(next((r for r in p.runs if r.text),p.runs[0] if p.runs else None)) if p.runs else '#243746'
    is_bold=any(r.bold for r in p.runs)
    ps=ParagraphStyle('dyn',parent=body,fontSize=min(size,28),leading=min(size,28)*1.17,textColor=colors.HexColor(col),alignment=align,spaceBefore=0,spaceAfter=4)
    if style_name.startswith('List Bullet'):
        return Paragraph(para_html(p),bullet,bulletText='•')
    if style_name.startswith('List Number'):
        return Paragraph(para_html(p),bullet,bulletText='')
    if size>=18: ps.spaceAfter=5
    if is_bold and size>=12: ps.keepWithNext=True
    return Paragraph(para_html(p),ps)

def cell_fill(cell):
    shd=cell._tc.get_or_add_tcPr().find(qn('w:shd'))
    return '#'+shd.get(qn('w:fill')) if shd is not None and shd.get(qn('w:fill')) not in (None,'auto') else '#FFFFFF'

def tflow(t):
    data=[]; fills=[]; widths=[]
    if t.rows:
        for c in t.rows[0].cells:
            tcw=c._tc.get_or_add_tcPr().find(qn('w:tcW')); widths.append(int(tcw.get(qn('w:w'))) if tcw is not None else 1)
    total=sum(widths) or 1; colw=[6.5*inch*w/total for w in widths]
    for ri,row in enumerate(t.rows):
        rr=[]
        for ci,c in enumerate(row.cells):
            text='<br/>'.join(para_html(p) for p in c.paragraphs if p.text.strip()) or ' '
            rr.append(Paragraph(text,ParagraphStyle('cell',parent=body,fontSize=8.2,leading=9.8,spaceAfter=0,textColor=INK)))
            fills.append((ri,ci,cell_fill(c)))
        data.append(rr)
    tbl=Table(data,colWidths=colw,repeatRows=1 if len(data)>2 else 0,hAlign='CENTER')
    cmds=[('GRID',(0,0),(-1,-1),.35,LINE),('VALIGN',(0,0),(-1,-1),'MIDDLE'),('LEFTPADDING',(0,0),(-1,-1),6),('RIGHTPADDING',(0,0),(-1,-1),6),('TOPPADDING',(0,0),(-1,-1),5),('BOTTOMPADDING',(0,0),(-1,-1),5)]
    for ri,ci,fill in fills: cmds.append(('BACKGROUND',(ci,ri),(ci,ri),colors.HexColor(fill)))
    tbl.setStyle(TableStyle(cmds)); return tbl

def iter_blocks(doc):
    for child in doc.element.body.iterchildren():
        if child.tag==qn('w:p'):
            from docx.text.paragraph import Paragraph
            yield Paragraph(child,doc)
        elif child.tag==qn('w:tbl'):
            from docx.table import Table as DTable
            yield DTable(child,doc)

def page_decor(canvas,doc):
    canvas.saveState(); n=canvas.getPageNumber()
    canvas.setStrokeColor(colors.HexColor('#D9E1E8')); canvas.setLineWidth(.4); canvas.line(inch,.47*inch,7.5*inch,.47*inch)
    canvas.setFont('Helvetica-Bold',7); canvas.setFillColor(MUTED); canvas.drawRightString(7.5*inch,10.62*inch,'COLUMBARY MANAGEMENT SYSTEM  |  USER MANUAL')
    canvas.setFont('Helvetica',7); canvas.drawString(inch,.28*inch,'Version 2  |  Administrator and Secretary Edition'); canvas.drawRightString(7.5*inch,.28*inch,f'Page {n}')
    canvas.restoreState()

docx=Document(SRC); story=[]
for block in iter_blocks(docx):
    if hasattr(block,'rows'):
        story.extend([tflow(block),Spacer(1,5)])
    else:
        story.append(pflow(block))

pdf=SimpleDocTemplate(str(OUT),pagesize=letter,leftMargin=inch,rightMargin=inch,topMargin=.72*inch,bottomMargin=.62*inch,title='Columbary Management System - Administrator and Secretary Manual',author='Diocesan Shrine and Parish of Our Lady of Fatima')
pdf.build(story,onFirstPage=page_decor,onLaterPages=page_decor)
print(OUT)
