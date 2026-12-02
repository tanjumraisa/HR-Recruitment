/**
 * HRMS – online job applications for the public job board (GitHub Pages).
 * Free "backend" that runs on Google: every application is saved in this Google Sheet
 * and the CV in a Google Drive folder. The HRMS app imports new rows with one click.
 *
 * SETUP (5 minutes)
 *  1. Create a new Google Sheet, e.g. "HRMS Applications".
 *  2. Extensions -> Apps Script. Delete everything and paste this whole file.
 *  3. Change SECRET_KEY below to your own long random text (keep it private).
 *  4. Deploy -> New deployment -> type "Web app"
 *       Execute as: Me      Who has access: Anyone
 *     Click Deploy, allow the permissions, copy the "Web app URL".
 *  5. In HRMS: Recruitment -> Job openings -> "Online apply settings":
 *     paste the Web app URL + the same SECRET_KEY, Save, then "Publish to job board" and push.
 */
const SECRET_KEY = 'CHANGE-ME-to-a-long-random-secret';
const SHEET_NAME = 'Applications';
const FOLDER_NAME = 'HRMS CVs';
const MAX_CV_BYTES = 5 * 1024 * 1024;
const HEADERS = ['Id', 'Received', 'JobId', 'JobTitle', 'Name', 'Email', 'Phone', 'ExperienceYears', 'Skills', 'CoverLetter', 'CvFileId', 'CvFileName', 'Status'];

function sheet_() {
  const ss = SpreadsheetApp.getActiveSpreadsheet();
  let sh = ss.getSheetByName(SHEET_NAME);
  if (!sh) { sh = ss.insertSheet(SHEET_NAME); sh.appendRow(HEADERS); sh.setFrozenRows(1); }
  return sh;
}

function folder_() {
  const it = DriveApp.getFoldersByName(FOLDER_NAME);
  return it.hasNext() ? it.next() : DriveApp.createFolder(FOLDER_NAME);
}

function json_(obj) {
  return ContentService.createTextOutput(JSON.stringify(obj)).setMimeType(ContentService.MimeType.JSON);
}

function clean_(v, max) { return String(v || '').trim().substring(0, max); }

// Job seeker submits the form on the public job board.
function doPost(e) {
  try {
    const d = JSON.parse(e.postData.contents);
    if (d.website) return json_({ ok: true });                       // spam bot filled the hidden field
    const name = clean_(d.name, 100), email = clean_(d.email, 150).toLowerCase(), phone = clean_(d.phone, 20);
    if (!name || !/^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(email)) return json_({ ok: false, error: 'Please enter your name and a valid e-mail.' });
    if (!d.cvBase64) return json_({ ok: false, error: 'Please attach your CV (PDF or DOCX).' });

    const bytes = Utilities.base64Decode(d.cvBase64);
    if (bytes.length > MAX_CV_BYTES) return json_({ ok: false, error: 'The CV is larger than 5 MB.' });
    const isPdf = bytes[0] === 0x25 && bytes[1] === 0x50 && bytes[2] === 0x44 && bytes[3] === 0x46;   // %PDF
    const isDocx = bytes[0] === 0x50 && bytes[1] === 0x4B;                                              // PK (zip)
    if (!isPdf && !isDocx) return json_({ ok: false, error: 'Only real PDF or DOCX files are accepted.' });

    const sh = sheet_();
    const dup = sh.getDataRange().getValues().some(r => String(r[2]) === String(d.jobId) && String(r[5]).toLowerCase() === email);
    if (dup) return json_({ ok: false, error: 'You have already applied for this job with this e-mail.' });

    const ext = isPdf ? '.pdf' : '.docx';
    const type = isPdf ? 'application/pdf' : 'application/vnd.openxmlformats-officedocument.wordprocessingml.document';
    const file = folder_().createFile(Utilities.newBlob(bytes, type, name.replace(/[^\w ]/g, '') + ' - job ' + d.jobId + ext));
    const id = Utilities.getUuid();
    sh.appendRow([id, new Date(), Number(d.jobId) || 0, clean_(d.jobTitle, 150), name, email, phone,
                  Number(d.experience) || 0, clean_(d.skills, 300), clean_(d.coverLetter, 2000), file.getId(), clean_(d.cvName, 150) || ('cv' + ext), 'New']);
    return json_({ ok: true, id: id });
  } catch (err) {
    return json_({ ok: false, error: 'Could not save the application. Please try again.' });
  }
}

// HRMS reads new applications (needs the secret key).
//   ?key=...&action=list          -> all rows with Status "New" (CV included as base64)
//   ?key=...&action=mark&id=...    -> marks one row as "Imported"
function doGet(e) {
  const p = e.parameter || {};
  if (p.key !== SECRET_KEY) return json_({ ok: false, error: 'Forbidden' });
  const sh = sheet_();
  const rows = sh.getDataRange().getValues();
  if (p.action === 'mark') {
    for (let i = 1; i < rows.length; i++) if (rows[i][0] === p.id) { sh.getRange(i + 1, 13).setValue('Imported'); return json_({ ok: true }); }
    return json_({ ok: false, error: 'Not found' });
  }
  const items = [];
  for (let i = 1; i < rows.length && items.length < 20; i++) {
    const r = rows[i];
    if (r[12] !== 'New') continue;
    let cv = '';
    try { cv = Utilities.base64Encode(DriveApp.getFileById(r[10]).getBlob().getBytes()); } catch (x) { }
    items.push({ id: r[0], received: r[1], jobId: r[2], jobTitle: r[3], name: r[4], email: r[5], phone: String(r[6]),
                 experience: r[7], skills: r[8], coverLetter: r[9], cvFileName: r[11], cvBase64: cv });
  }
  return json_({ ok: true, items: items });
}
