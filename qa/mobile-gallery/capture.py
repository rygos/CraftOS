"""Capture the actual app framebuffer on an isolated fresh hosted API34 guest."""
import hashlib, json, pathlib, re, struct, subprocess, sys, time
from xml.etree import ElementTree as ET
name, output, source = sys.argv[1:]
out=pathlib.Path(output)
def adb(*args):
    return subprocess.check_output(['docker','exec',name,'adb','-s','emulator-5554',*args],timeout=30)
def ui():
    adb('shell','uiautomator','dump','/sdcard/window.xml')
    root=ET.fromstring(adb('shell','cat','/sdcard/window.xml'))
    return [n.attrib for n in root.iter('node') if n.get('package')=='de.craftos.craftos_mobile']
def labels(n):
    return [n.get('text',''),n.get('content-desc','')]
def visible(nodes,s,exact=False):
    return any(s==x if exact else s in x for n in nodes for x in labels(n))
def bounds(n):
    a=tuple(map(int,re.findall(r'\d+',n['bounds'])))
    assert len(a)==4 and a[2]>a[0] and a[3]>a[1]
    return a
def click(n):
    l,t,r,b=bounds(n)
    adb('shell','input','tap',str((l+r)//2),str((t+b)//2))
    time.sleep(.5)
def find(s,exact=True,kind=None):
    nodes=ui()
    return next((n for n in nodes if (not kind or n.get('class')==kind) and n.get('enabled')=='true' and any(x==s if exact else s in x for x in labels(n))),None)
def tap(s,exact=True,kind=None):
    n=find(s,exact,kind)
    assert n is not None, 'Expected visible synthetic control: '+s
    click(n)
def await_label(s):
    for _ in range(10):
        if visible(ui(),s): return
        time.sleep(.6)
    raise AssertionError('Expected visible synthetic screen label: '+s)
def scroll():
    n=next(n for n in ui() if n.get('class')=='android.widget.ScrollView')
    l,t,r,b=bounds(n)
    x=l+min(50,(r-l)//4)
    adb('shell','input','swipe',str(x),str(t+(b-t)*8//10),str(x),str(t+(b-t)*2//10),'500')
    time.sleep(.4)
records=[]
def capture(filename,caption):
    time.sleep(.5)
    assert ui(), 'Actual CraftOS foreground semantics unavailable'
    focus=adb('shell','dumpsys','window','displays').decode()
    assert any('de.craftos.craftos_mobile' in line for line in focus.splitlines() if 'mCurrentFocus' in line)
    png=adb('exec-out','screencap','-p')
    assert png.startswith(b'\x89PNG\r\n\x1a\n') and len(png)<1000000
    w,h=struct.unpack('>II',png[16:24])
    assert w>0 and h>0
    (out/filename).write_bytes(png)
    records.append(dict(file=filename,caption=caption,width=w,height=h,sha256=hashlib.sha256(png).hexdigest()))
    (out/'manifest.json').write_text(json.dumps(dict(source_commit=source,platform='Android API 34 x86_64 KVM emulator',network='none',data='synthetic, no account or backend',apk_sha256=adb('shell','pm','path','de.craftos.craftos_mobile').strip().decode() and subprocess.check_output(['docker','exec',name,'sha256sum','/opt/app.apk']).decode().split()[0],captures=records),ensure_ascii=False,indent=2)+'\n')
    print('Captured actual Android framebuffer:', filename,w,h,flush=True)
assert adb('shell','getprop','sys.boot_completed').strip()==b'1'
assert adb('shell','getprop','ro.build.version.sdk').strip()==b'34'
assert adb('shell','getprop','ro.product.cpu.abi').strip()==b'x86_64'
await_label('Systemstatus')
await_label('System-API nicht erreichbar')
capture('01-systemstatus.png','Systemstatus ohne Backend-Verbindung (isoliertes Testgerät)')
tap('Dunkelmodus')
capture('02-systemstatus-dunkel.png','Dunkelmodus, ohne Backend-Verbindung')
tap('Dunkelmodus')
tap('Manuelles Aufmaß')
await_label('Rechteck ausmessen')
tap('Meter')
await_label('0,001 bis 999,999 m')
for idx,v in enumerate(['4','3','2.5']):
    nodes=ui()
    fields=sorted([n for n in nodes if n.get('class')=='android.widget.EditText' and n.get('enabled')=='true'],key=lambda n:bounds(n)[1])
    assert len(fields)==3,'Three native edit fields expected before input'
    click(fields[idx])
    # Input goes through actual Android view. Dismiss IME after each entry.
    adb('shell','input','text',v)
    adb('shell','input','keyevent','KEYCODE_BACK')
    time.sleep(.5)
    assert any(n.get('text','').replace(',','.')==v for n in ui() if n.get('class')=='android.widget.EditText'),'Typed synthetic value not visible'
nodes=ui()
fields=sorted([n for n in nodes if n.get('class')=='android.widget.EditText' and n.get('enabled')=='true'],key=lambda n:bounds(n)[1])
assert [n.get('text','').replace(',','.') for n in fields]==['4','3','2.5']
for _ in range(4):
    n=find('Kontur schließen',False,'android.widget.CheckBox')
    if n: break
    scroll()
assert n is not None
click(n)
assert find('Kontur schließen',False,'android.widget.CheckBox')['checked']=='true'
capture('03-aufmass-eingabe.png','Manuelles Aufmaß: synthetische Eingabe 4 × 3 × 2,5 m, geschlossene Kontur')
values=[('14 m','14 Meter'),('12 m²','12 Quadratmeter'),('30 m³','30 Kubikmeter')]
for _ in range(8):
    nodes=ui()
    lines={line.strip() for n in nodes for v in labels(n) for line in v.splitlines()}
    if all(any(v in lines for v in a) for a in values): break
    scroll()
else: raise AssertionError('Exact three result labels not simultaneously visible')
capture('04-aufmass-ergebnis.png','Echte Berechnung: 14 m Umfang, 12 m² Fläche, 30 m³ Volumen')

