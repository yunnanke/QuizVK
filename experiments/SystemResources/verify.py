import subprocess, socket, time, json, tempfile, pathlib, struct
ROOT=pathlib.Path(__file__).parent
DLL=str(ROOT/'bin/Release/net8.0/SystemResources.dll')
DATA=ROOT/'evidence'
DATA.mkdir(exist_ok=True)
tmp=pathlib.Path(tempfile.mkdtemp(prefix='quizvk-pz03-'))
good=tmp/'input.json'; good.write_text('{"Correct":[11,12],"Selected":[12,11],"Points":15}')
results=[]; metrics=[]
def start(*args): return subprocess.Popen(['dotnet',DLL,*map(str,args)],stdout=subprocess.PIPE,stderr=subprocess.PIPE,text=True,encoding='utf-8')
def port():
 with socket.socket() as s: s.bind(('127.0.0.1',0)); return s.getsockname()[1]
def receive():
 n=port(); p=start('receive',n); assert p.stdout.readline().startswith('READY'); return n,p
def finish(p):
 out,err=p.communicate(timeout=15); return {'exit':p.returncode,'stdout':out,'stderr':err}
def measure(p,label):
 cmd=f"Get-Process -Id {p.pid} | Select-Object Id,ProcessName,HandleCount,@{{n='Threads';e={{$_.Threads.Count}}}},WorkingSet64,PrivateMemorySize64,CPU | ConvertTo-Json -Compress"
 x=subprocess.run(['powershell','-NoProfile','-Command',cmd],capture_output=True,text=True); metrics.append({'phase':label,'metrics':json.loads(x.stdout)})
n,r=receive(); measure(r,'after start'); sender=start('send',n,good,2500,3,'--split'); assert sender.stdout.readline().startswith('CONNECTED'); measure(r,'connected before exchange')
connections=subprocess.run(['powershell','-NoProfile','-Command',f'Get-NetTCPConnection -OwningProcess {r.pid},{sender.pid} | Select-Object OwningProcess,LocalAddress,LocalPort,RemoteAddress,RemotePort,State | ConvertTo-Json'],capture_output=True,text=True)
# After frames but before EOF: a separate synthetic client allows receiver sampling.
s=finish(sender); rr=finish(r); assert rr['exit']==0 and 'EOF frames=3' in rr['stdout']; results.append({'case':'three split frames and sender close','sender':s,'receiver':rr,'pass':True})
for name,payload,expected in [('partial-header',b'\x00\x00','EndOfStreamException'),('partial-body',struct.pack('>i',10)+b'{}','EndOfStreamException'),('oversized',struct.pack('>i',65537),'InvalidDataException')]:
 n,r=receive()
 with socket.create_connection(('127.0.0.1',n)) as c: c.sendall(payload)
 rr=finish(r); assert rr['exit']==1 and expected in rr['stderr']; results.append({'case':name,'receiver':rr,'pass':True})
n=port()
with socket.socket() as listener:
 listener.bind(('127.0.0.1',n)); listener.listen(); sender=start('send',n,good,500,10000); peer,_=listener.accept(); peer.setsockopt(socket.SOL_SOCKET,socket.SO_LINGER,struct.pack('hh',1,0)); peer.close(); ss=finish(sender)
assert ss['exit']==1; results.append({'case':'receiver reset','sender':ss,'pass':True})
n,r=receive(); measure(r,'single run after start'); c=socket.create_connection(('127.0.0.1',n)); measure(r,'during scenario'); c.sendall(struct.pack('>i',2)+b'{}'); time.sleep(.2); measure(r,'after frame before EOF'); c.close(); finish(r)
n,r=receive(); c=socket.create_connection(('127.0.0.1',n)); rr=finish(r); c.close(); assert rr['exit']==1 and 'IOException' in rr['stderr']; results.append({'case':'read timeout','receiver':rr,'pass':True})
p=start('verify-files',tmp/'files'); rr=finish(p); assert rr['exit']==0 and rr['stdout'].count('PASS ')==4; results.append({'case':'file lifecycle four cases','result':rr,'pass':True})
evidence={'date':time.strftime('%Y-%m-%d %H:%M:%S'),'system':subprocess.run(['cmd','/c','ver'],capture_output=True,text=True).stdout.strip(),'dotnet':subprocess.run(['dotnet','--version'],capture_output=True,text=True).stdout.strip(),'metrics':metrics,'connections':connections.stdout,'checks':results,'temporary_data':str(tmp)}
(DATA/'results.json').write_text(json.dumps(evidence,ensure_ascii=False,indent=2),encoding='utf-8')
print(json.dumps(evidence,ensure_ascii=False,indent=2))

