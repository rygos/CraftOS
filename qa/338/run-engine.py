"""One standard Docker runner; owned immutable IDs, no runtime published ports."""
import os
from pathlib import Path
import re
import secrets
import subprocess
import tempfile
import time

safe=['--cap-drop=ALL','--security-opt=no-new-privileges','--user','1654:1654','--pids-limit','512']
run='craftos-qa338-'+secrets.token_hex(12)
label='craftos.qa338='+run
volume=run+'-wire'
ids=[]
images={}
volume_created=False

def docker(*args,check=True,timeout=120):
    result=subprocess.run(['docker',*map(str,args)], stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, timeout=timeout)
    if check and result.returncode:
        raise RuntimeError('Docker '+str(args[0])+' failed')
    return result.stdout.strip(),result.returncode

def inspect_owned(id):
    found,rc=docker('inspect','--format','{{index .Config.Labels "craftos.qa338"}}',id,check=False)
    if rc or found!=run: raise RuntimeError('Container ownership mismatch')

def create(name,args,*cmd):
    id,_=docker('create','--name',run+'-'+name,'--label',label,*args,*cmd)
    if not re.fullmatch(r'[0-9a-f]{64}',id): raise RuntimeError('Invalid returned ID')
    ids.append(id)
    inspect_owned(id)
    return id

def exec_(id,*cmd,check=True):
    inspect_owned(id)
    return docker('exec',id,*cmd,check=check)

def wait(id,*cmd):
    for _ in range(60):
        if exec_(id,*cmd,check=False)[1]==0:return
        time.sleep(.5)
    raise RuntimeError('Private component not ready')

def ns(id):
    val,_=exec_(id,'readlink','/proc/self/ns/net')
    if not re.fullmatch(r'net:\[[0-9]+\]',val):raise RuntimeError('No namespace identity')
    return val

def mode_isolated(id,mode):
    inspect_owned(id)
    observed,_=docker('inspect','--format','{{.HostConfig.NetworkMode}}',id)
    ports,_=docker('inspect','--format','{{json .HostConfig.PortBindings}}',id)
    if observed!=mode or ports not in ('{}','null'):raise RuntimeError('Unexpected namespace mode or published ports')

def main():
    global volume_created
    # Build uses network for pinned public SDK downloads; runtimes remain none.
    for target in ['base','guest']:
        name=run+'-'+target
        if docker('image','inspect',name,check=False)[1]==0:raise RuntimeError('Image tag collision')
        print('Build target '+target,flush=True)
        docker('build','--label',label,'--target',target,'--build-arg','ACCEPT_ANDROID_SDK_LICENSE=yes','-f','qa/338/Containerfile','-t',name,'.',timeout=1200)
        identity,_=docker('image','inspect','--format','{{.Id}}',name)
        found,_=docker('image','inspect','--format','{{index .Config.Labels "craftos.qa338"}}',name)
        if not re.fullmatch(r'sha256:[0-9a-f]{64}',identity) or found!=run:raise RuntimeError('Image identity mismatch')
        images[target]=(name,identity)
        print('Built pinned QA target '+target,flush=True)
    if docker('volume','inspect',volume,check=False)[1]==0:raise RuntimeError('Volume collision')
    created,_=docker('volume','create','--label',label,volume)
    if created!=volume:raise RuntimeError('Unexpected created volume name')
    volume_created=True
    owned,_=docker('volume','inspect','--format','{{index .Labels "craftos.qa338"}}',volume)
    if owned!=run:raise RuntimeError('Volume ownership mismatch')
    init=create('init',['--network','none','--cap-drop=ALL','--cap-add=CHOWN','--security-opt=no-new-privileges','--user','0:0','-v',volume+':/wire:rw'],images['base'][0],
                'bash','-ec','chmod 0700 /wire; chown 1654:1654 /wire')
    docker('start','-a',init)
    backend=create('backend',['--network','none',*safe,'--read-only','--tmpfs','/tmp:rw,noexec,nosuid,nodev,size=16m,mode=1777'],images['base'][0],'python3','-B','/opt/relay.py','backend')
    mode_isolated(backend,'none')
    docker('start',backend)
    wait(backend,'test','-f','/tmp/topology/ready')
    wire=create('wire',['--network','container:'+backend,*safe,'--read-only','-v',volume+':/wire:rw'],images['base'][0],'python3','-B','/opt/relay.py','wire')
    mode_isolated(wire,'container:'+backend)
    docker('start',wire)
    wait(wire,'test','-S','/wire/backend.sock')
    if ns(backend)!=ns(wire):raise RuntimeError('Relay is not in exact backend namespace')
    print('Actual backend/helper shared isolated namespace',flush=True)
    with tempfile.TemporaryDirectory(prefix='craftos-qa338-') as tmp:
        pem=Path(tmp)/'run-ca.pem'
        public,_=exec_(backend,'cat','/tmp/topology/ca.pem')
        if not public.startswith('-----BEGIN CERTIFICATE-----') or 'PRIVATE KEY' in public:raise RuntimeError('Public CA only')
        pem.write_text(public+'\n')
        pem.chmod(0o644)
        group=str(os.stat('/dev/kvm').st_gid)
        guest=create('guest',['--network','none',*safe,'--device','/dev/kvm:/dev/kvm:rw','--group-add',group,
                              '-v',volume+':/wire:ro'],images['guest'][0],'bash','/opt/topology/run-guest.sh')
        inspect_owned(guest)
        docker('cp',pem,guest+':/tmp/run-ca.pem')
        docker('start',guest)
        # Exact namespace separation observed before probe completes.
        for _ in range(20):
            val,rc=exec_(guest,'readlink','/proc/self/ns/net',check=False)
            if not rc:break
            time.sleep(.2)
        else:raise RuntimeError('Guest container not running')
        if val==ns(backend):raise RuntimeError('Guest shares backend namespace')
        mode_isolated(guest,'none')
        print('Actual guest network none, distinct namespace, no published ports',flush=True)
        status,_=docker('wait',guest,timeout=450)
        log,_=docker('logs',guest,check=False)
        # Only known fixed evidence; no guest raw logs or certificates.
        lines=[l for l in log.splitlines() if re.fullmatch(r'(?:Actual isolated Android API34 x86_64 guest|(?:guest_[a-z0-9_]+|topology_result)=(?:pass|fail))',l)]
        for l in lines:print(l,flush=True)
        if status!='0' or 'topology_result=pass' not in lines:raise RuntimeError('Guest topology not accepted')

try:
    main()
finally:
    cleanup_ok=True
    for id in reversed(ids):
        try:
            inspect_owned(id)
            docker('rm','-f',id)
            if docker('inspect',id,check=False)[1]==0:raise RuntimeError('Container remains')
        except Exception:cleanup_ok=False
    found,rc=docker('volume','inspect','--format','{{index .Labels "craftos.qa338"}}',volume,check=False)
    if volume_created and rc==0:
        if found!=run:cleanup_ok=False
        else:
            _,rc=docker('volume','rm',volume,check=False)
            cleanup_ok &= rc==0 and docker('volume','inspect',volume,check=False)[1]!=0
    for name,identity in reversed(list(images.values())):
        found,rc=docker('image','inspect','--format','{{index .Config.Labels "craftos.qa338"}} {{.Id}}',name,check=False)
        if rc==0 and found==run+' '+identity:
            _,rc=docker('image','rm',name,check=False)
            cleanup_ok &= rc==0 and docker('image','inspect',name,check=False)[1]!=0
        elif rc==0:cleanup_ok=False
    # A daemon error is not proof that names disappeared.
    cleanup_ok &= docker('info','--format','{{.ServerVersion}}',check=False)[1]==0
    print('Scoped container, volume and owned image-tag cleanup='+('pass' if cleanup_ok else 'fail'),flush=True)
    if not cleanup_ok:raise RuntimeError('Owned cleanup incomplete')
