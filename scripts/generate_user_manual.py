from pathlib import Path
from docx import Document
from docx.shared import Inches, Pt, RGBColor
from docx.enum.text import WD_ALIGN_PARAGRAPH
from docx.enum.table import WD_TABLE_ALIGNMENT, WD_CELL_VERTICAL_ALIGNMENT
from docx.enum.section import WD_SECTION
from docx.enum.style import WD_STYLE_TYPE
from docx.oxml import OxmlElement
from docx.oxml.ns import qn

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "outputs"
OUT.mkdir(exist_ok=True)
DOCX = OUT / "Columbary_Management_System_Admin_and_Secretary_Manual_v2.docx"
ICON = ROOT / "src" / "Columbary.Desktop" / "Assets" / "main-app-icon.png"

NAVY = "17324D"; BLUE = "2E5E87"; PALE = "EAF1F7"; GOLD = "D5A93B"
GREEN = "26734D"; RED = "A24B32"; INK = "243746"; MUTED = "667684"
WHITE = "FFFFFF"; LIGHT = "F4F7FA"; LINE = "CBD7E1"; PURPLE = "694C86"

def shade(cell, fill):
    tcPr = cell._tc.get_or_add_tcPr(); shd = tcPr.find(qn('w:shd'))
    if shd is None: shd = OxmlElement('w:shd'); tcPr.append(shd)
    shd.set(qn('w:fill'), fill)

def borders(cell, color=LINE, size="6"):
    tcPr = cell._tc.get_or_add_tcPr(); el = tcPr.find(qn('w:tcBorders'))
    if el is None: el = OxmlElement('w:tcBorders'); tcPr.append(el)
    for edge in ('top','left','bottom','right','insideH','insideV'):
        tag = qn('w:'+edge); node = el.find(tag)
        if node is None: node = OxmlElement('w:'+edge); el.append(node)
        node.set(qn('w:val'),'single'); node.set(qn('w:sz'),size); node.set(qn('w:color'),color)

def margins(cell, top=90, start=130, bottom=90, end=130):
    tcPr=cell._tc.get_or_add_tcPr(); tcMar=tcPr.first_child_found_in('w:tcMar')
    if tcMar is None: tcMar=OxmlElement('w:tcMar'); tcPr.append(tcMar)
    for side,val in [('top',top),('start',start),('bottom',bottom),('end',end)]:
        x=tcMar.find(qn('w:'+side))
        if x is None: x=OxmlElement('w:'+side); tcMar.append(x)
        x.set(qn('w:w'),str(val)); x.set(qn('w:type'),'dxa')

def set_cell_width(cell, dxa):
    tcPr=cell._tc.get_or_add_tcPr(); tcW=tcPr.find(qn('w:tcW'))
    if tcW is None: tcW=OxmlElement('w:tcW'); tcPr.append(tcW)
    tcW.set(qn('w:w'),str(dxa)); tcW.set(qn('w:type'),'dxa')

def fixed_table(table, widths):
    table.autofit=False; table.alignment=WD_TABLE_ALIGNMENT.CENTER
    tblPr=table._tbl.tblPr; layout=tblPr.find(qn('w:tblLayout'))
    if layout is None: layout=OxmlElement('w:tblLayout'); tblPr.append(layout)
    layout.set(qn('w:type'),'fixed')
    tblW=tblPr.find(qn('w:tblW')); tblW.set(qn('w:w'),str(sum(widths))); tblW.set(qn('w:type'),'dxa')
    grid=table._tbl.tblGrid
    for child in list(grid): grid.remove(child)
    for w in widths:
        col=OxmlElement('w:gridCol'); col.set(qn('w:w'),str(w)); grid.append(col)
    for row in table.rows:
        for c,w in zip(row.cells,widths): set_cell_width(c,w); margins(c); c.vertical_alignment=WD_CELL_VERTICAL_ALIGNMENT.CENTER

def font(run, size=10.5, bold=False, color=INK, name="Aptos"):
    run.font.name=name; run._element.get_or_add_rPr().rFonts.set(qn('w:ascii'),name); run._element.rPr.rFonts.set(qn('w:hAnsi'),name)
    run.font.size=Pt(size); run.bold=bold; run.font.color.rgb=RGBColor.from_string(color)

def field(paragraph, instruction):
    r=paragraph.add_run(); begin=OxmlElement('w:fldChar'); begin.set(qn('w:fldCharType'),'begin')
    instr=OxmlElement('w:instrText'); instr.set(qn('xml:space'),'preserve'); instr.text=instruction
    sep=OxmlElement('w:fldChar'); sep.set(qn('w:fldCharType'),'separate')
    txt=OxmlElement('w:t'); txt.text='1'; rr=OxmlElement('w:r'); rr.append(txt)
    end=OxmlElement('w:fldChar'); end.set(qn('w:fldCharType'),'end')
    r._r.extend([begin,instr,sep,rr,end]); font(r,8.5,color=MUTED)

def add_text(doc, text, size=10.5, bold=False, color=INK, align=None, after=5, before=0):
    p=doc.add_paragraph(); p.paragraph_format.space_before=Pt(before); p.paragraph_format.space_after=Pt(after); p.paragraph_format.line_spacing=1.12
    if align is not None: p.alignment=align
    font(p.add_run(text),size,bold,color); return p

def add_bullets(doc, items, color=INK):
    for item in items:
        p=doc.add_paragraph(style='List Bullet'); p.paragraph_format.space_after=Pt(3); p.paragraph_format.line_spacing=1.1
        font(p.add_run(item),10.2,color=color)

def heading(doc, number, title, subtitle=None):
    p=doc.add_paragraph(); p.paragraph_format.space_after=Pt(2)
    r=p.add_run(number); font(r,10,bold=True,color=GOLD)
    r=p.add_run("  "+title); font(r,20,bold=True,color=NAVY)
    if subtitle: add_text(doc,subtitle,9.5,color=MUTED,after=9)
    rule=doc.add_paragraph(); rule.paragraph_format.space_after=Pt(9)
    pPr=rule._p.get_or_add_pPr(); pBdr=OxmlElement('w:pBdr'); bottom=OxmlElement('w:bottom')
    for k,v in [('val','single'),('sz','12'),('space','1'),('color',GOLD)]: bottom.set(qn('w:'+k),v)
    pBdr.append(bottom); pPr.append(pBdr)

def h2(doc, text):
    p=doc.add_paragraph(); p.paragraph_format.space_before=Pt(8); p.paragraph_format.space_after=Pt(4); p.paragraph_format.keep_with_next=True
    font(p.add_run(text),12.5,bold=True,color=BLUE); return p

def callout(doc, label, text, tone='blue'):
    palette={'blue':(PALE,BLUE),'green':('E9F4EE',GREEN),'gold':('FFF6DD','7A5A00'),'red':('FBEDEA',RED),'purple':('F2ECF7',PURPLE)}
    fill,accent=palette[tone]; t=doc.add_table(rows=1,cols=1); fixed_table(t,[9360]); c=t.cell(0,0); shade(c,fill); borders(c,accent,'8')
    p=c.paragraphs[0]; p.paragraph_format.space_after=Pt(0); font(p.add_run(label.upper()+"  "),9,bold=True,color=accent); font(p.add_run(text),9.8,color=INK)
    doc.add_paragraph().paragraph_format.space_after=Pt(1)

def steps(doc, items):
    t=doc.add_table(rows=len(items),cols=2); fixed_table(t,[650,8710])
    for i,(title,detail) in enumerate(items,1):
        a,b=t.rows[i-1].cells; shade(a,BLUE); borders(a,WHITE); borders(b,LINE)
        p=a.paragraphs[0]; p.alignment=WD_ALIGN_PARAGRAPH.CENTER; font(p.add_run(str(i)),11,bold=True,color=WHITE)
        p=b.paragraphs[0]; font(p.add_run(title+". "),10.2,bold=True,color=NAVY); font(p.add_run(detail),10.2,color=INK)
    doc.add_paragraph().paragraph_format.space_after=Pt(1)

def matrix(doc, headers, rows, widths):
    t=doc.add_table(rows=1,cols=len(headers)); fixed_table(t,widths)
    for c,txt in zip(t.rows[0].cells,headers):
        shade(c,NAVY); borders(c,NAVY); p=c.paragraphs[0]; font(p.add_run(txt),9.2,bold=True,color=WHITE)
    for ri,row in enumerate(rows):
        cells=t.add_row().cells
        for c,w,txt in zip(cells,widths,row):
            set_cell_width(c,w); margins(c); borders(c); c.vertical_alignment=WD_CELL_VERTICAL_ALIGNMENT.CENTER
            if ri%2: shade(c,LIGHT)
            p=c.paragraphs[0]; font(p.add_run(str(txt)),9.1,bold=(c is cells[0]),color=INK)
    doc.add_paragraph().paragraph_format.space_after=Pt(1); return t

def page(doc): doc.add_page_break()

doc=Document(); sec=doc.sections[0]
sec.page_width=Inches(8.5); sec.page_height=Inches(11); sec.top_margin=Inches(.72); sec.bottom_margin=Inches(.65); sec.left_margin=Inches(1); sec.right_margin=Inches(1); sec.header_distance=Inches(.3); sec.footer_distance=Inches(.3)
styles=doc.styles
normal=styles['Normal']; normal.font.name='Aptos'; normal.font.size=Pt(10.5); normal.font.color.rgb=RGBColor.from_string(INK)
for s,size,col in [('Heading 1',20,NAVY),('Heading 2',13,BLUE),('Heading 3',11.5,NAVY)]:
    st=styles[s]; st.font.name='Aptos Display'; st.font.size=Pt(size); st.font.bold=True; st.font.color.rgb=RGBColor.from_string(col)
    st.paragraph_format.space_before=Pt(10); st.paragraph_format.space_after=Pt(5); st.paragraph_format.keep_with_next=True
for s in ['List Bullet','List Number']:
    st=styles[s]; st.font.name='Aptos'; st.font.size=Pt(10.2); st.paragraph_format.left_indent=Inches(.28); st.paragraph_format.first_line_indent=Inches(-.18)

# Running header/footer
header=sec.header; hp=header.paragraphs[0]; hp.alignment=WD_ALIGN_PARAGRAPH.RIGHT; font(hp.add_run('COLUMBARY MANAGEMENT SYSTEM  |  USER MANUAL'),8,bold=True,color=MUTED)
footer=sec.footer; ft=footer.add_table(rows=1,cols=2,width=Inches(6.5)); fixed_table(ft,[6000,3360]); ft.cell(0,0).paragraphs[0].text='Version 2  |  Administrator and Secretary Edition'
font(ft.cell(0,0).paragraphs[0].runs[0],8,color=MUTED); fp=ft.cell(0,1).paragraphs[0]; fp.alignment=WD_ALIGN_PARAGRAPH.RIGHT; font(fp.add_run('Page '),8,color=MUTED); field(fp,'PAGE'); font(fp.add_run(' of '),8,color=MUTED); field(fp,'NUMPAGES')
for c in ft.rows[0].cells:
    for edge in ('top','left','bottom','right','insideH','insideV'):
        pass

# Cover
add_text(doc,'OFFICIAL USER GUIDE',10,bold=True,color=GOLD,align=WD_ALIGN_PARAGRAPH.CENTER,after=26,before=34)
if ICON.exists():
    p=doc.add_paragraph(); p.alignment=WD_ALIGN_PARAGRAPH.CENTER; p.add_run().add_picture(str(ICON),width=Inches(1.45)); p.paragraph_format.space_after=Pt(18)
add_text(doc,'COLUMBARY',30,bold=True,color=NAVY,align=WD_ALIGN_PARAGRAPH.CENTER,after=0)
add_text(doc,'MANAGEMENT SYSTEM',30,bold=True,color=BLUE,align=WD_ALIGN_PARAGRAPH.CENTER,after=12)
add_text(doc,'Administrator and Secretary Manual',16,bold=True,color=INK,align=WD_ALIGN_PARAGRAPH.CENTER,after=24)
callout(doc,'Purpose','A practical, role-based guide for donor records, niche management, receipts, vouchers, annual maintenance, inurnments, accounting, reports, printing, security, and backup.','gold')
add_text(doc,'Default organization',9,color=MUTED,align=WD_ALIGN_PARAGRAPH.CENTER,after=2,before=35)
add_text(doc,'Diocesan Shrine and Parish of Our Lady of Fatima',12,bold=True,color=NAVY,align=WD_ALIGN_PARAGRAPH.CENTER,after=2)
add_text(doc,'The organization identity printed by the app follows the Administration settings.',9,color=MUTED,align=WD_ALIGN_PARAGRAPH.CENTER,after=18)
add_text(doc,'Version 2  |  August 2026',10,bold=True,color=GREEN,align=WD_ALIGN_PARAGRAPH.CENTER)

page(doc); heading(doc,'01','Start Here','Use this page to understand roles, safeguards, and the recommended daily sequence.')
h2(doc,'The operating principle')
add_text(doc,'Enter every transaction from the actual paper or source document, verify the document number before saving, and create a verified backup before closing the program.')
matrix(doc,['Area','Secretary','Administrator'],[
('Donor profiles','Create, view, and update','Same, plus remove erroneous niche assignments with a reason'),
('Inurnments','Schedule, edit, complete, or delete records','Same, plus full oversight'),
('Receipts/vouchers','Create; same-day correction rules apply','Create, edit, cancel, delete, and reprint'),
('Accounting','Operational entry and permitted reports','Full journals, corrections, locks, chart, and reports'),
('Print Designer','Not shown','Design, preview, save draft, and publish'),
('Administration','Not shown','Users, organization, signatories, logo, blocks, audit log'),
('Backup/restore','Create and restore when authorized','Create, restore, and coordinate recovery'),
], [2200,3580,3580])
callout(doc,'Security','A Secretary may edit, delete, or reprint a financial transaction only when the administrator has allowed transaction editing, the Secretary created it, and it is still the same secured application business day. Profile and inurnment edits remain available without that same-day limit.','red')
h2(doc,'Recommended daily flow')
steps(doc,[('Sign in','Confirm your own name and role at the upper-right.'),('Review','Check the Dashboard, overdue items, and the next 14 days of inurnments.'),('Encode','Work from paper receipts, vouchers, deposits, and supporting files.'),('Reconcile','Review today’s registers and totals before leaving.'),('Back up','Create and verify a .cmbak package on the approved USB drive.')])

page(doc); heading(doc,'02','Sign In and Navigate','The main window opens maximized after a successful login.')
h2(doc,'Local account')
steps(doc,[('Enter credentials','Type the assigned username and password.'),('Sign in','A wrong username or password produces a clear warning.'),('Change a temporary password','When prompted, choose a private password and save it.'),('Confirm identity','Check the displayed account name and role before encoding.')])
h2(doc,'Google sign-in, when configured')
add_bullets(doc,['Choose Continue with Google and select the Google account registered by the Administrator.','Google verifies identity; the app assigns the role stored locally for the exact matching email address.','If the browser confirmation tab stays open, close it and return to the app. Use local sign-in if authorized.'])
h2(doc,'Navigation')
matrix(doc,['Control','What it does'],[
('Navigation toggle','Beside the organization name; collapses or expands the left navigation panel.'),
('Register/entry switch','Near the signed-in account area; switches between Add New Entry and Expand Register where offered.'),
('Escape key','Closes modal or pop-up windows without saving.'),
('Double-click','Opens the selected donor, document, journal line, aging item, or other supported detail.'),
('Enter in Search','Runs the search when the search box is not empty.'),
], [2200,7160])
callout(doc,'Reminder','Never use another person’s login. Prepared by fields and the audit trail use the signed-in account.','gold')

page(doc); heading(doc,'03','Dashboard and Niche Map','Find donors quickly and identify niches requiring attention.')
h2(doc,'Dashboard')
add_bullets(doc,['Review donor and niche totals, balances, annual-maintenance status, and upcoming inurnments.','Select Scheduled to open Inurnments; the nearest pending schedule is highlighted.','The dashboard retains overdue inurnments until they are updated as completed or otherwise corrected.','The schedule window covers the next 14 days, not only the current week.'])
h2(doc,'Niche map')
steps(doc,[('Choose a block','Use the current block names from Block Management.'),('Search','Enter a donor name or niche code.'),('Open','Select an assigned niche to view its donor profile; select an available niche to begin assignment.'),('Verify','Confirm the physical location and supporting file before saving.')])
matrix(doc,['Indicator','Meaning'],[
('Available color','May be assigned after physical and documentary verification.'),
('Assigned / occupied','Has a donor profile; open it for transactions and inurnments.'),
('Due indicator','The donor has an unpaid charge.'),
('Purple text','Payment status, missing payment, or historical placeholder information requires verification.'),
], [2400,6960])
callout(doc,'Niche code','Codes use block + two-digit row + floor, such as A01-1. The number after the letter is the row; the number after the dash is the floor level from bottom to top.','blue')

page(doc); heading(doc,'04','Donor Profiles and Niche Assignment','Search first to prevent duplicate people and duplicate assignments.')
steps(doc,[('Find the record','Search Donors by name or niche, or locate the niche on the map.'),('Open the profile','Double-click a donor row or select the assigned niche.'),('Verify identity','Check full name, contact number, email, address, date acquired, niche label, and remarks.'),('Update','Choose Edit Profile, correct the information, and Save.'),('Recheck','Reopen the profile and confirm the saved value.')])
h2(doc,'What the profile brings together')
matrix(doc,['Panel','Use'],[
('Niche and remarks','Current block name, word level/row, new code, contract details, and verification notes.'),
('Inurnments','Scheduled and completed names, dates, time, and count.'),
('Invoice','Combined unpaid charges with editable due date and printable/email-ready details.'),
('Statement of Account','Full donor transaction activity and current balance display.'),
('Transaction actions','Record payment/donation, reprint receipt, and permitted corrections.'),
], [2550,6810])
h2(doc,'Removing an incorrect assignment - Administrator')
add_bullets(doc,['Right-click the niche and choose the deletion/removal option.','Enter a clear reason. The audit log records the action.','The niche becomes available only when no linked accounting transactions or inurnment records remain.','Correct or remove linked records first; never let a new donor inherit another donor’s transactions.'])
callout(doc,'Do not delete to correct history','Use Cancel for a paper document that exists but was cancelled. Use Delete only for an erroneous database record that should not exist, subject to permissions and dependencies.','red')

page(doc); heading(doc,'05','Invoices, Amounts Due, and Transaction History','Use the right view for the question being answered.')
matrix(doc,['View','Shows','Best use'],[
('Invoice','Selected or combined unpaid charges; default due date is 30 days','A clear request for payment and email reminder'),
('Statement of Account','Donor transaction activity and displayed balance','Formal account record and verification'),
('Transaction History','All payments, donations, charges, advances, and related entries','Research and audit of the donor account'),
], [1900,3760,3700])
h2(doc,'Create and send an invoice reminder')
steps(doc,[('Open the donor profile','Choose Invoice for unpaid charges.'),('Review particulars','Confirm Add Charge descriptions, amount, invoice number, and due date.'),('Print if needed','Preview and print the invoice.'),('Email reminder','The browser opens a prepared message with greeting, letter date, bold invoice details, balance, due date, staff name, organization name, and available logo.'),('Review before sending','Confirm the recipient and all figures in the signed-in Google mail account.')])
callout(doc,'Deleted invoices','Deleting an invoice requires a reason and removes it from invoice-management views; it does not silently erase the underlying valid accounting charge unless that charge is separately corrected under accounting controls.','gold')

page(doc); heading(doc,'06','Record a Payment or Donation','Receipts support multiple purposes or accounts on one paper acknowledgement receipt.')
steps(doc,[('Open entry','From Receipts & Accounts choose Record a Donation / Payment, or use the donor profile.'),('Find the donor','Type the name or niche code; suggestions refresh without replacing typed characters.'),('Confirm the date and AR number','Today is the default. Match the actual paper AR# and continuing sequence.'),('Complete breakdown','Three lines appear initially. Enter a description, amount, and account code for each used line; add more if needed.'),('Review total','The total receipt must equal the sum of all nonblank breakdown lines.'),('Choose an action','Save keeps the modal workflow; Save and Print opens the acknowledgement-receipt design; Next saves, clears, and advances the AR number.')])
h2(doc,'Account selection')
add_bullets(doc,['Receipt account dropdowns include active 1xxx, 2xxx, and 4xxx accounts, including administrator-created accounts.','Type an account code to jump to or match the correct account.','A payment of a charge reduces the relevant receivable; direct collections may go to the appropriate income or trust-fund account.','Cash-on-Hand is created automatically in the double entry and does not appear as an extra donor statement line.'])
callout(doc,'Annual maintenance','Use 2500 Annual Maintenance Trust Fund for annual-maintenance collections and include the four-digit coverage year in the description, for example “Annual maintenance payment for 2026.”','purple')
callout(doc,'Duplicate number','If an AR# is reported as used, search the AR number across all dates. A valid posted or cancelled record keeps the number reserved; a fully deleted record releases it.','red')

page(doc); heading(doc,'07','Annual Maintenance','Assess only eligible unpaid niche accounts, then send the correct communication.')
h2(doc,'Current accounting flow')
matrix(doc,['Event','Account / result'],[
('Annual assessment','1200 Annual Maintenance Fee Receivable'),
('Payment received','2500 Annual Maintenance Trust Fund; description must include the coverage year'),
('Partial payment','The remaining assessment stays outstanding'),
('Full payment','The item leaves the unpaid list and becomes eligible for a thank-you notice'),
], [2700,6660])
steps(doc,[('Set year and rate','Choose the maintenance year and amount.'),('Confirm due date','The default is 30 days from today and remains editable.'),('Assess','The posting date is the day Set Rate and Assess is clicked, so a locked January-June period is not disturbed.'),('Review unpaid list','Search by donor or niche. The total collectible appears on screen.'),('Open a donor','Double-click an unpaid row to record payment or edit contact details.'),('Notify','Send reminders only to unpaid assessments and thank-you messages to fully paid accounts.')])
callout(doc,'Email eligibility','Only niches with at least one completed inurnment receive annual-maintenance reminder or thank-you email options. Reserved niches with no completed inurnment receive no email. A missing email address can be added later, after which a thank-you message may still be sent.','green')
callout(doc,'Legacy account','Code 4200 may remain for historical records, but new annual-maintenance payment workflow uses 2500. The app recognizes the coverage year and paid amount when determining outstanding balances.','gold')

page(doc); heading(doc,'08','Inurnment Scheduling and Records','Use the current term “inurnment” throughout the program and documents.')
steps(doc,[('Open Inurnments','Scheduled Notification and Inurnment Records expand the register automatically.'),('Add New Entry','Search the assigned niche by donor name or niche code.'),('Schedule','Enter the deceased person’s name, scheduled date, and time.'),('Complete','After the service, record the actual inurnment date and mark it completed.'),('Verify','Completed records leave Schedule Notification and remain in Inurnment Records and the donor profile.')])
h2(doc,'List behavior')
add_bullets(doc,['Pending records appear first, sorted by the nearest scheduled date.','Completed records are shown newest to oldest for the selected year.','Year navigation shows only years actually present in the records.','Search covers all years; an empty search shows the default current-year list.','Press Enter in a populated search box to search; double-click a row to view or edit it.'])
callout(doc,'Overdue schedule','An overdue schedule remains on the Dashboard until it is completed, rescheduled, or corrected. Do not delete it merely to remove the alert.','red')

page(doc); heading(doc,'09','Deposit and Check Vouchers','Default registers show today; document-number searches cover all dates.')
h2(doc,'Deposit Voucher (DEP#)')
steps(doc,[('Prepare','Choose Prepare Deposit Voucher.'),('Enter','Confirm DEP#, date, bank, description, and deposited receipts/cash.'),('Accounting','The standard transfer is Debit 1020 Cash-in-Bank and Credit 1000 Cash-on-Hand.'),('Save','Use Save or Save and Print. Prepared by and Checked by print according to the published design.')])
h2(doc,'Check Voucher (CV#)')
steps(doc,[('Prepare','Choose Prepare Check Voucher; the modal prioritizes the itemized breakdown.'),('Identify','Enter CV#, voucher date, payee, particulars, check number, bank, and check date.'),('Break down','Three lines appear initially. Select an active 1xxx, 2xxx, or 5xxx account for each amount and description; add lines as needed.'),('Verify','Gross/total check amount updates from the breakdown total.'),('Save and print','Print the voucher. When offered, review or edit the uppercase check payee and print the check using the published design.')])
callout(doc,'Multiple expenses','A voucher with several breakdown accounts appears as Various Expenses in compact views; its full breakdown and register sundries show every account.','blue')
callout(doc,'Payroll','For salaries or employee benefits, itemize each deduction (SSS, PhilHealth, Pag-IBIG, other payable, etc.) separately. The compensation-and-deduction table prints only for those payroll-related accounts.','gold')

page(doc); heading(doc,'10','Petty Cash and Journal Vouchers','Petty Cash Vouchers are memoranda until replenishment; Journal Vouchers post balanced corrections.')
h2(doc,'Petty Cash Voucher (PCV#)')
add_bullets(doc,['Use Prepare Petty Cash Voucher and complete the three initial breakdown lines.','A PCV records the supporting petty-cash disbursement but does not post the expense to the general ledger by itself.','The imprest monitor shows opening petty-cash fund, unreplenished PCVs, cash expected on hand, and replenishment need.','Print the PCV register; sundries appear on the printable register only.','Create a replenishment Check Voucher for the selected PCV range. The description suggests the first and last PCV numbers, and expenses post through that Check Voucher.','The default replenishment payee is “Petty Cash Custodian c/o [signed-in name].”'])
h2(doc,'Journal Voucher (JV#)')
steps(doc,[('Choose date','Use an open accounting date.'),('Describe purpose','State the reason and supporting document.'),('Enter lines','Provide at least one debit and one credit; three lines appear initially and more may be added.'),('Balance','Total debits must equal total credits.'),('Save or print','Use Save or Save and Print. Search JV numbers across all dates and double-click register rows for details.')])
callout(doc,'Locked period','If SQLite reports that the accounting period is locked, do not change the computer clock. Post a documented adjusting Journal Voucher in an open period or ask the Administrator to review the lock.','red')

page(doc); heading(doc,'11','Registers, Search, Edit, Cancel, and Delete','Every visible document number should correspond to a posted or cancelled register record.')
matrix(doc,['Action','Effect','Number'],[
('View Transactions','Uses the selected beginning and ending dates','No change'),
('Search AR/CV/DEP/PCV/JV','Searches the specified document number across all dates','No change'),
('Edit','Corrects the supported details and accounting breakdown','Remains reserved'),
('Mark as Cancelled','Keeps a visible CANCELLED record with zero accounting effect','Remains reserved'),
('Delete Record','Removes an erroneous record and its valid linked posting, subject to permissions','Reusable after complete deletion'),
('Print','Previews/prints the selected date range or document','No change'),
], [2050,5010,2300])
h2(doc,'Safe correction workflow')
steps(doc,[('Search first','Find the document across all dates.'),('Open details','Double-click the register row.'),('Choose Edit','Editing controls appear in the detail window, not as a permanent tab button.'),('Explain','Supply the reason when canceling or deleting.'),('Verify','Return to the register, search the number again, and confirm the journal/report effect.')])
callout(doc,'Preserve paper sequence','Prefer Mark as Cancelled when a pre-printed paper number was spoiled or cancelled. It preserves the numbering trail. Delete only a database mistake that should never have existed.','gold')

page(doc); heading(doc,'12','Accounting and Reports','Double-entry posting keeps the general ledger balanced while donor statements remain readable.')
h2(doc,'Accounting tabs')
matrix(doc,['Feature','Purpose'],[
('Chart of Accounts','Admin adds/edits active codes and descriptions; forms refresh their dropdowns.'),
('Journal / All Transactions','Review postings from receipts, deposits, check vouchers, and JVs; double-click for detail.'),
('General Ledger','Review activity and balance by account; print for a selected period.'),
('Statement of Assets, Liabilities, and Fund Equity','Formal statement with Prepared by and Noted by.'),
('Statement of Receipts and Disbursements','Actual receipt and check-voucher disbursement activity; petty-cash memoranda are not double-counted.'),
('A/R Aging Summary','Groups unpaid charges by age; search or double-click to record full/partial payment.'),
('Cash Position / Bank Reconciliation','Monitor Cash-on-Hand, banks, deposits, disbursements, and reconciling items.'),
('Inventory','Track stock-in, sales, quantity on hand, and month-end posting.'),
('Cash-Basis Income / RCBN','Reports collected 4xxx income for a selected period and computes the admin-set percentage.'),
('Budget and Variance','Compares budget to actual; F = favorable and U = unfavorable.'),
], [3100,6260])
callout(doc,'Cash basis','A receivable is not collected income. Cash-basis income recognizes the applicable income or trust-fund allocation when payment is received. Partial payments recognize only the amount collected.','green')

page(doc); heading(doc,'13','Administration - Users and Organization','Administrator-only controls define identity, access, and printed presentation.')
h2(doc,'User Accounts')
steps(doc,[('Create','Enter username, display name, email, role, temporary password, and active status.'),('Assign role','Choose Administrator or Secretary.'),('Control transaction editing','Enable or disable Allow transaction editing for a Secretary.'),('Reset','Issue a temporary password when required; the user changes it at next sign-in.'),('Deactivate carefully','Never deactivate or demote the final active Administrator.')])
h2(doc,'Organization and signatories')
add_bullets(doc,['Maintain the organization name, address, contact number, and logo.','Set Prepared by, Checked by, and Approved/Noted by names where applicable. Prepared by defaults to the signed-in user.','Printed signatory names appear in uppercase above their signature lines according to the form design.','Update the parish priest or other standing signatory promptly when assignments change.'])
h2(doc,'Blocks and niches')
add_bullets(doc,['Add or rename blocks and manage the niches within each block.','The donor profile and remarks use the current block name; renaming must propagate to display labels rather than retaining an old saint name.','Before deleting a niche, confirm there is no donor, accounting, or inurnment dependency.'])
callout(doc,'Google role mapping','Google proves the email identity; the local User Account supplies the role and permissions. The email address must match exactly and the local account must be active.','blue')

page(doc); heading(doc,'14','Administration - Audit, Period Lock, and Corrections','Use these controls to protect the integrity of the records.')
h2(doc,'Audit Log')
add_bullets(doc,['Filter by date/time, user, role, action, record type, record ID/document number, reason, or keyword.','Search values changed by the user. Supported updates show before and after data when captured.','Double-click an event to inspect the connected donor, receipt, voucher, invoice, inurnment, user, or other supporting record.','Export or print supporting reports when conducting a review.'])
h2(doc,'Locking accounting periods')
steps(doc,[('Complete the period','Reconcile receipts, vouchers, bank records, journals, and reports.'),('Back up','Create a verified backup after the latest change.'),('Choose lock-through date','For a July 1, 2026 opening, lock through June 30, 2026 - not July 1.'),('Enter reason','State the accounting period and authority for the lock.'),('Lock','Existing records stay searchable and printable; new posting to the locked dates is rejected.')])
h2(doc,'Corrections')
add_bullets(doc,['Use a Journal Voucher for bookkeeping corrections; the donor Statement of Account has no reversal button.','When editing a source document or saving a JV, reopen affected registers and reports to confirm they recalculated.','Never create an artificial Cash-on-Hand entry for a mere acquisition or unverified historical receivable.'])
callout(doc,'Reconciliation preview','When the app proposes a legacy correction, review the full preview, create a verified backup, and apply only the listed pre-opening or system-generated items. Correct post-opening records must remain untouched.','red')

page(doc); heading(doc,'15','Print Designer, Preview, and Email','Published designs control the actual preview and printed output.')
h2(doc,'Print Designer - Administrator')
add_bullets(doc,['Select the document type, orientation, and published template.','Add static text or choose a dynamic field such as user name, payee, donor, check number, bank, date, amount, or amount in words.','Drag objects; resize width and height; set font, size, bold, uppercase, alignment, label visibility, and text color.','Double-click a label to edit its wording. Hide/delete an object or restore hidden objects as appropriate.','Save Draft while working; Publish to make the layout active for operational printing.','Use Preview / Test Print and confirm Letter-paper fit, wrapping, signatures, timestamp, and printer offsets.'])
h2(doc,'Printing')
add_bullets(doc,['Registers print in landscape with organization identity, period, timestamp, page X of Y, readable fonts, totals, and sundries where required.','The preview uses a white page background. After printing, the preview closes and the app returns to the register.','For a dotted-matrix printer, verify paper size, orientation, and 100%/actual-size behavior before a production batch.'])
h2(doc,'Email')
add_bullets(doc,['The app opens the default browser/mail page; the user reviews and sends from the currently signed-in Google account.','Invoice and annual-maintenance reminders use the same formal message pattern and append the organization name to the subject.','The organization logo may appear at the bottom when supported by the browser/email composition method.'])

page(doc); heading(doc,'16','Backup, Restore, and Moving to Another Computer','The current edition is designed for one active computer at a time.')
h2(doc,'Create the end-of-day backup')
steps(doc,[('Insert media','Connect the approved USB flash drive or choose an approved backup folder.'),('Open Backup & Continuity','Choose Destination and Create Backup.'),('Wait for verification','Confirm the .cmbak path, SHA-256 checksum, timestamp, and success status.'),('Verify the file','Check that the package exists before safely ejecting the USB drive.'),('Close the app','The close reminder appears when changes are not in a verified backup.')])
h2(doc,'Restore a selected backup')
steps(doc,[('Stop encoding','Make sure no other copy is being used.'),('Create a safety backup','Protect the current database before replacement.'),('Choose backup','Select Choose Backup File and Restore and browse to the desired .cmbak.'),('Confirm identity','Check the source computer, creation time, and sequence information.'),('Restore','The package and checksums are verified; the app retains a timestamped safety copy and restarts.')])
callout(doc,'What is included','The verified package includes the SQLite database and its transactions, donors, users, roles, settings, account codes, audit trail, document sequences, and print-template file. Restore replaces the local database; it does not merge two computers’ separate edits.','green')
callout(doc,'No shared network folder','Do not open the same SQLite database simultaneously from multiple computers through a network folder. Use one active computer and verified backup transfer until a client-server edition is implemented.','red')

page(doc); heading(doc,'17','Secretary Daily Desk Guide','A compact routine for safe day-to-day operation.')
matrix(doc,['When','Secretary checklist'],[
('Start of day','Sign in; confirm name/role; review Dashboard; inspect overdue and 14-day inurnment schedule; confirm today’s register dates.'),
('Before entry','Locate the donor/niche; compare paper number; verify date, amount, description, and account code.'),
('After receipt','Confirm breakdown total; save once; print if required; search AR# if uncertain.'),
('During the day','Update donor contacts; maintain inurnment schedules; send eligible invoice/maintenance messages after review.'),
('Before close','Review today’s Receipts, Deposit, Check Voucher, PCV, and JV registers; report unresolved differences.'),
('End of day','Create verified USB backup; confirm checksum/time; safely eject; close the app.'),
], [1800,7560])
h2(doc,'Secretary stop-and-ask situations')
add_bullets(doc,['The requested posting date is locked.','A document number is reported as used but cannot be found after an all-date search.','A niche cannot be removed because linked transactions or inurnments exist.','A balance changes unexpectedly after an edit or journal entry.','A browser email recipient, invoice amount, or organization identity is incorrect.','A backup verification fails or the newest backup cannot be identified.'])
callout(doc,'Best evidence','When reporting an issue, record the exact message, signed-in user, donor/niche, document number, date/time, and the action immediately before the error.','blue')

page(doc); heading(doc,'18','Administrator Control Checklist','Use this cycle to keep users, accounting, and recovery controls healthy.')
matrix(doc,['Frequency','Administrator action'],[
('Daily','Review critical audit events and unresolved errors; confirm verified backup completion.'),
('Weekly','Review active users, secretary edit permission, overdue inurnments, A/R aging, annual-maintenance exceptions, and document-number gaps.'),
('Monthly','Reconcile bank, Cash-on-Hand, petty cash, receipts, deposits, checks, journals, inventory, and financial statements.'),
('Month-end','Review Cash-Basis Income / RCBN, drill into account transactions, set percentage, print computation, and prepare the Check Voucher if payable.'),
('Before lock','Complete reconciliation, print reports, create verified backup, then lock through the approved closing date.'),
('After changes','Confirm chart updates appear in receipt/voucher dropdowns; publish tested print templates; inspect audit before/after values.'),
], [1800,7560])
h2(doc,'Minimum month-end report set')
add_bullets(doc,['Trial Balance and General Ledger','Statement of Assets, Liabilities, and Fund Equity','Statement of Receipts and Disbursements','Cash Position and Bank Reconciliation','A/R Aging Summary','Cash-Basis Income / RCBN computation','Receipt, Deposit, Check Voucher, Petty Cash, and Journal registers'])
callout(doc,'Balanced books','A balanced Trial Balance means total debits equal total credits. It does not by itself prove that every account classification or source document is correct; reconciliation and supporting registers remain essential.','gold')

page(doc); heading(doc,'19','Troubleshooting and Quick Answers','Resolve common issues without damaging the audit trail.')
matrix(doc,['Message / symptom','What to do'],[
('Wrong credentials','Check username, password, Caps Lock, and active status; ask Admin to reset a temporary password.'),
('Google verified but app did not sign in','Confirm exact email match to an active local user; close the browser tab and return; use local sign-in if authorized.'),
('UNIQUE constraint on receipt/document','Search the number across all dates. Inspect posted/cancelled records and linked transaction groups before any deletion.'),
('Accounting period is locked','Use an open-date adjusting JV or ask Admin to review the lock; never change the computer clock.'),
('Niche cannot be deleted','Resolve linked receipt, charge, journal, invoice, or inurnment records first.'),
('Amount in list is only first breakdown line','Reopen the document and confirm all breakdown lines and their total; escalate if the register does not recalculate.'),
('Print looks enlarged or clipped','Check Letter paper, orientation, published design, printer offsets, and actual-size/fit behavior.'),
('Report appears stale','Refresh/reopen after saving; verify source journal lines and date range; report exact document IDs if it remains stale.'),
('Backup rejected','Use the original .cmbak; do not rename internal files or unzip/repack the package.'),
], [3150,6210])
h2(doc,'Essential terms')
matrix(doc,['Term','Meaning'],[
('Charge / receivable','An amount the donor still owes.'),('Receipt','Proof of money collected, with one or more account breakdown lines.'),('Trust fund','Amount collected and held for a designated purpose, such as annual maintenance or inurnment.'),('Cancelled','Visible zero-effect document that keeps its number reserved.'),('Deleted','Erroneous database record removed; number may be reused only after all links are removed.'),('Verified backup','Checksum-tested .cmbak package suitable for recovery or transfer.')
], [2200,7160])

# Core properties
doc.core_properties.title='Columbary Management System - Administrator and Secretary Manual'
doc.core_properties.subject='Version 2 operations and controls'
doc.core_properties.author='Diocesan Shrine and Parish of Our Lady of Fatima'
doc.core_properties.keywords='columbary, administrator, secretary, accounting, backup, user manual'
doc.save(DOCX)
print(DOCX)
