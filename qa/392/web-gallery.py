"""QA-only capture instrumentation and bounded PNG manifest. Never publish raw state."""
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import struct
import subprocess
import sys

ROOT=Path(__file__).resolve().parents[2]
PLAN=json.loads((ROOT/'qa/392/web-plan.json').read_text())
SOURCE='5ce5cb2ff586e75357b412c5e4cdea5e35e03f12'
assert PLAN['source']==SOURCE
PATTERN=re.compile(r'[0-9]{2}-[a-z0-9-]+')
all_captures=[(entry,capture) for entry in PLAN['files'] for capture in entry['captures']]
all_captures += [({'path':c['test']},c) for c in PLAN['labCaptures']]
assert len(all_captures)==56 and len({c['slug'] for _,c in all_captures})==56

def prepare():
    # Exact checked-in tests are instrumented in disposable runner only;
    # all original code/assertions remain. No actual product change.
    helper=ROOT/'tests/e2e/gallery_capture.ts'
    if helper.exists():raise RuntimeError('Gallery helper collision')
    shutil.copyfile(ROOT/'qa/392/gallery_capture.ts',helper)
    for entry in PLAN['files']:
        name=entry['path']
        if not re.fullmatch(r'tests/e2e/[a-z0-9-]+\.spec\.ts',name):raise RuntimeError('Invalid plan path')
        path=ROOT/name
        sha=subprocess.check_output(['git','hash-object',str(path)],text=True).strip()
        if sha!=entry['blob']:raise RuntimeError('Pinned test source changed')
        original=path.read_text().splitlines(keepends=True)
        for capture in sorted(entry['captures'],key=lambda x:x['line'],reverse=True):
            i=capture['line']-1
            if original[i].rstrip('\r\n')!=capture['anchor']:raise RuntimeError('Pinned assertion changed')
            slug=capture['slug'];page=capture['page']
            if not PATTERN.fullmatch(slug) or page not in ('page','member','dispatcher'):raise RuntimeError('Invalid plan capture')
            indent=re.match(r'\s*',original[i]).group()
            original.insert(i+1,indent+f"await captureGallery({page}, '{slug}');\n")
        path.write_text("import { captureGallery } from './gallery_capture';\n"+''.join(original))
    helper_text=helper.read_text()
    lab=ROOT/'tests/e2e/lab-gallery.ts'
    if lab.exists():raise RuntimeError('Lab replay helper collision')
    lab.write_text(helper_text+'\n'+(ROOT/'qa/392/lab-gallery.ts').read_text())
    corrections=ROOT/'tests/e2e/lab-corrections.ts'
    if subprocess.check_output(['git','hash-object',str(corrections)],text=True).strip()!=PLAN['labSource']['corrections']:
        raise RuntimeError('Pinned lab corrections changed')
    code=corrections.read_text()
    anchor="  await expect(record).toContainText(id);"
    lines=code.splitlines(keepends=True)
    if lines[79].strip()!=anchor.strip():raise RuntimeError('Pinned approved lab month landmark changed')
    lines.insert(80,"  await captureGallery(applicant, '54-labor-monatsfreigabe', {origin:new URL(address).origin,known:[owner,reviewer]});\n")
    corrections.write_text(helper_text+'\n'+''.join(lines))
    local=ROOT/'tests/integration/local_lab_smoke.py'
    if subprocess.check_output(['git','hash-object',str(local)],text=True).strip()!=PLAN['labSource']['local']:
        raise RuntimeError('Pinned lab harness changed')
    code=local.read_text()
    old="env={key: os.environ[key] for key in ('HOME', 'PATH', 'PLAYWRIGHT_BROWSERS_PATH')"
    if code.count(old)!=1:raise RuntimeError('Pinned lab environment changed')
    code=code.replace(old,"env={key: os.environ[key] for key in ('HOME', 'PATH', 'PLAYWRIGHT_BROWSERS_PATH', 'CRAFTOS_GALLERY_DIR', 'CRAFTOS_GALLERY_SOURCE')",1)
    target="    for row in rows:\n        if row['name'] in (CORRECTIONS, PERIODS, WEEK, WARNINGS):"
    snippet="""    # Gallery-only read-only replay on the real fresh lab before any fixture mutation.
    if first and browser:
        from datetime import datetime, timedelta
        review_match = re.search(r'Prüfeinsatz Nordhafen · ([0-9]{2}\\.[0-9]{2}\\.[0-9]{4}) ·', output)
        if review_match:
            day = (datetime.strptime(review_match[1], '%d.%m.%Y').date() - timedelta(days=7)).isoformat()
            try:
                screenshot = subprocess.run(['node', 'lab-gallery.ts'], cwd=ROOT/'tests/e2e', timeout=150,
                    input=json.dumps(dict(address=address[0],access=access,reviewer=reviewer,day=day)),text=True,
                    stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL,
                    env={key:os.environ[key] for key in ('HOME','PATH','PLAYWRIGHT_BROWSERS_PATH','CRAFTOS_GALLERY_DIR','CRAFTOS_GALLERY_SOURCE') if key in os.environ})
                if screenshot.returncode:print('Optional lab gallery replay incomplete',flush=True)
            except subprocess.TimeoutExpired:
                print('Optional lab gallery replay incomplete',flush=True)
"""
    if code.count(target)!=1:raise RuntimeError('Pinned lab replay anchor changed')
    local.write_text(code.replace(target,snippet+target,1))
    print('Exact synthetic feature screenshot landmarks prepared: 56',flush=True)

def finalize(raw,dest):
    if not raw.is_absolute() or not dest.is_absolute() or dest.exists():raise RuntimeError('Invalid gallery path')
    dest.mkdir(mode=0o700)
    entries=[]
    total_bytes=0
    for entry,capture in all_captures:
        slug=capture['slug']; png=raw/(slug+'.png'); state=raw/(slug+'.status')
        row={'id':slug,'test':entry['path'],'sourceLine':capture['line'],'status':'not-captured','fixture':'test.sh' if slug[:2]>='51' else 'migrated synthetic integration'}
        if state.exists():
            if not state.is_file() or state.is_symlink() or state.stat().st_size>32:raise RuntimeError('Invalid capture state file')
            value=state.read_text().strip()
            if value not in ('captured','withheld','capture-failed'):raise RuntimeError('Invalid capture state')
            row['status']=value
        if row['status']=='captured':
            if not png.is_file() or png.is_symlink() or not 1000<=png.stat().st_size<=8*1024*1024:
                raise RuntimeError('Invalid captured PNG')
            data=png.read_bytes()
            total_bytes+=len(data)
            if total_bytes>128*1024*1024:raise RuntimeError('Gallery exceeds total byte bound')
            if data[:16]!=b'\x89PNG\r\n\x1a\n\x00\x00\x00\rIHDR':raise RuntimeError('PNG header mismatch')
            width,height=struct.unpack('>II',data[16:24])
            if not 240<=width<=2400 or not 320<=height<=2400:raise RuntimeError('Unexpected viewport')
            row.update(file=png.name,width=width,height=height,sha256=hashlib.sha256(data).hexdigest())
            (dest/png.name).write_bytes(data)
        elif png.exists():raise RuntimeError('Unexpected screenshot without successful capture')
        entries.append(row)
    runtime_outcome=os.environ.get('CRAFTOS_GALLERY_HOST_OUTCOME')
    if runtime_outcome not in ('success','failure','skipped','cancelled'):raise RuntimeError('Gallery runtime status missing')
    manifest={'source':SOURCE,'synthetic':True,'runtimeOutcome':runtime_outcome,'captureMethod':'actual Chromium viewport on migrated synthetic PostgreSQL/Kestrel/Vite integration fixture','entries':entries}
    (dest/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n')
    print('Actual PNG count: '+str(sum(row['status']=='captured' for row in entries))+' / '+str(len(entries)),flush=True)
    if not any(row['status']=='captured' for row in entries):raise RuntimeError('No captured screenshots')

if __name__=='__main__':
    if sys.argv[1:] == ['prepare']:prepare()
    elif len(sys.argv)==4 and sys.argv[1]=='finalize':finalize(Path(sys.argv[2]),Path(sys.argv[3]))
    else:raise SystemExit(2)
