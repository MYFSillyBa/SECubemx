"""Optional native Windows UIA3 acceptance. Requires pywin32 and comtypes; only targets the launched PID."""
import ctypes, json, os, sys, tempfile, time, subprocess
from pathlib import Path
import win32gui, win32process
import comtypes.client as cc
cc.GetModule("UIAutomationCore.dll")
from comtypes.gen import UIAutomationClient as U
a=cc.CreateObject(U.CUIAutomation8,interface=U.IUIAutomation)
tmp=Path(tempfile.mkdtemp(prefix="SECubemx-native-UX3-"))
f=tmp/"时钟验证.espmx"
seed={"Name":"UXClockNative3","Target":"esp32s3","CpuFrequencyMHz":240,"Framework":"PlatformIO","Pins":[{"Pin":6,"Function":"UART1_TX","Label":"UX_TX"}],"Peripherals":[{"Kind":"UART","Instance":"UART1","Parameters":{"BaudRate":"115200"}}]}
f.write_text(json.dumps(seed,ensure_ascii=False),encoding="utf-8")
exe=str(Path(sys.argv[1]).resolve()); si=subprocess.STARTUPINFO();si.dwFlags|=subprocess.STARTF_USESHOWWINDOW;si.wShowWindow=0
p=subprocess.Popen([exe,str(f)],cwd=os.path.dirname(exe),startupinfo=si)
def wait(fn,goal,seconds=12):
    deadline=time.monotonic()+seconds
    while time.monotonic()<deadline:
        value=fn()
        if value:return value
        time.sleep(.12)
    raise AssertionError(goal)
def hwnd():
    out=[]
    def visit(h,_):
        if win32process.GetWindowThreadProcessId(h)[1]==p.pid and 'UXClockNative3' in win32gui.GetWindowText(h):out.append(h)
        return True
    win32gui.EnumWindows(visit,None)
    return out[0] if out else 0
def get(prop,val,timeout=6):
    return wait(lambda:win.FindFirst(4,a.CreatePropertyCondition(prop,val)),str(val),timeout)
def byid(val):return get(30011,val)
def byname(val):return get(30005,val)
def invoke(el):
    el.GetCurrentPattern(10000).QueryInterface(U.IUIAutomationInvokePattern).Invoke();time.sleep(.25)
def val(el):return el.GetCurrentPattern(10002).QueryInterface(U.IUIAutomationValuePattern).CurrentValue
def write(el,txt):
    el.GetCurrentPattern(10002).QueryInterface(U.IUIAutomationValuePattern).SetValue(txt);time.sleep(.2)
def read():return json.loads(f.read_text(encoding="utf-8-sig"))
n=0
def check(c,msg):
    global n
    if not c:raise AssertionError(msg)
    n+=1;print('PASS '+msg,flush=True)
try:
    h=wait(hwnd,'Project window not found',45);win=a.ElementFromHandle(h)
    check(win.CurrentProcessId==p.pid,'native window opened disposable project')
    print('Win32 DPI',ctypes.windll.user32.GetDpiForWindow(h),'bounds',win32gui.GetWindowRect(h),'framework',win.CurrentFrameworkId,'provider',win.CurrentProviderDescription,flush=True)
    invoke(byname('时钟配置'))
    check(val(byid('EspClockCpuMHz'))=='240','CPU exposed as editable control with 240 MHz')
    check(val(byid('EspClockUART1Rate'))=='115200','enabled UART1 exposes real rate input')
    write(byid('EspClockCpuMHz'),'１６０ MHz');write(byid('EspClockRtcSource'),'__not_a_clock__')
    invoke(byid('EspClockApply'));msg=byid('EspClockFeedback').CurrentName
    check('支持' in msg or '无效' in msg,'invalid second field produces explanation: '+msg)
    invoke(byname('保存'));check(read()['CpuFrequencyMHz']==240,'invalid batch not saved')
    invoke(byid('EspClockRevert'));check(val(byid('EspClockCpuMHz'))=='240','revert failed batch restores previous CPU')
    write(byid('EspClockCpuMHz'),'１６０ MHz');write(byid('EspClockUART1Rate'),'230.4 kbaud')
    invoke(byid('EspClockApply')); invoke(byname('保存'))
    model=read();check(model['CpuFrequencyMHz']==160 and next(x for x in model['Peripherals'] if x['Instance']=='UART1')['Parameters']['BaudRate']=='230400','typed MHz / kbaud persisted together')
    invoke(byname('引脚与配置'));invoke(byname('时钟配置'));check(val(byid('EspClockCpuMHz'))=='160' and val(byid('EspClockUART1Rate'))=='230400','navigation preserves normalized clock state')
    write(byid('EspClockCpuMHz'),'80');invoke(byname('保存'));check(read()['CpuFrequencyMHz']==80,'Save applies valid pending clock')
    print(f'{n} native Windows acceptance checks passed. {f}',flush=True)
finally:
    if p.poll() is None:
        if hwnd():win32gui.PostMessage(hwnd(),0x10,0,0)
        try:p.wait(timeout=4)
        except subprocess.TimeoutExpired:p.terminate();p.wait(timeout=10)



# Cover Explorer/file association startup, not only an already-open workspace.
def check_startup_recovery(label,contents,wanted_reason):
    global p,win
    path=tmp/(label+'.espmx'); path.write_bytes(contents)
    p=subprocess.Popen([exe,str(path)],cwd=os.path.dirname(exe),startupinfo=si)
    def named_window(title):
        hs=[]
        def visit(h,_):
            if win32process.GetWindowThreadProcessId(h)[1]==p.pid and win32gui.GetWindowText(h)==title:hs.append(h)
            return True
        win32gui.EnumWindows(visit,None)
        return hs[0] if hs else 0
    try:
        h=wait(lambda:named_window('无法打开工程'),label+' did not show a recoverable error',20);win=a.ElementFromHandle(h)
        check(bool(win.FindFirst(4,a.CreatePropertyCondition(30005,path.name))),label+': identifies the affected file')
        controls=win.FindAll(4,a.CreateTrueCondition());names=[controls.GetElement(i).CurrentName or "" for i in range(controls.Length)]
        check(any(wanted_reason in name for name in names),label+': specific read / schema error')
        invoke(byname('返回欢迎页'));h=wait(lambda:named_window('SECubemx'),'no main window',8);win=a.ElementFromHandle(h)
        invoke(byname('新建 ESP32 工程'));check(bool(wait(lambda:named_window('SECubemx — 新建工程'),'welcome page cannot start normal work',12)),label+': normal new-project flow still usable')
        check(path.read_bytes()==contents,label+': original bytes unchanged')
    finally:
        if p.poll() is None:
            h=named_window('SECubemx — 新建工程') or named_window('SECubemx')
            if h:win32gui.PostMessage(h,0x10,0,0)
            try:p.wait(timeout=4)
            except subprocess.TimeoutExpired:p.terminate();p.wait(timeout=10)

check_startup_recovery('损坏工程',b'{"Name":"truncated","Pins":[','JSON')
check_startup_recovery('未知版本',b'{"FormatVersion":999,"Name":"Future"}','版本')
print(f'{n} total native Windows acceptance checks passed.',flush=True)
