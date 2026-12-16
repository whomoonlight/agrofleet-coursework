"""Checks the native Android 0.2 flow on a dedicated emulator."""
import argparse
from pathlib import Path
import re
import subprocess as sp
import tempfile
import time
import xml.etree.ElementTree as ET

parser=argparse.ArgumentParser()
parser.add_argument("serial")
parser.add_argument("--adb",default="adb")
args=parser.parse_args()
adb=[args.adb,"-s",args.serial]
app="ru.agrofleet.coursework"
root=Path(__file__).resolve().parents[1]
screens=root/"artifacts/documentation/screenshots"

def call(*args):
    return sp.check_output(adb+list(args))

def shell(*args):
    return call("shell",*args).decode().strip()

def ui():
    shell("uiautomator","dump","/sdcard/agro-next.xml")
    return list(ET.fromstring(call("exec-out","cat","/sdcard/agro-next.xml")).iter("node"))

def labels(nodes):
    return [n.get("text") or n.get("content-desc") for n in nodes if n.get("text") or n.get("content-desc")]

def find(nodes,text):
    return next((n for n in nodes if n.get("text")==text or n.get("content-desc")==text),None)

def require(nodes,text):
    found=find(nodes,text)
    assert found is not None, (text,labels(nodes))
    return found

def bounds(node):
    return [int(n) for n in re.findall(r"\d+",node.get("bounds"))]

def click(node):
    a,b,c,d=bounds(node)
    shell("input","tap",str((a+c)//2),str((b+d)//2))
    time.sleep(.6)

def back():
    shell("input","keyevent","4")
    time.sleep(.5)

def shot(name):
    (screens/name).write_bytes(call("exec-out","screencap","-p"))

def launch():
    activity=shell("cmd","package","resolve-activity","--brief",app).splitlines()[-1]
    result=shell("am","start","-W","-n",activity)
    assert "Status: ok" in result,result
    time.sleep(2)

def section(name):
    for _ in range(10):
        nodes=ui()
        title=find(nodes,name)
        if title is not None:
            y=bounds(title)[1]
            buttons=[x for x in nodes if x.get("text")=="Открыть"]
            near=[x for x in buttons if abs(bounds(x)[1]-y)<125]
            if near:
                click(min(near,key=lambda x:abs(bounds(x)[1]-y)))
                return
        shell("input","swipe","410","1320","410","470","550")
    raise AssertionError((name,labels(ui())))

def choose_download(name):
    time.sleep(3)
    nodes=ui()
    if find(nodes,name) is None:
        menu=next((x for x in nodes if x.get("content-desc") in ("Show roots","Open navigation drawer","Показать корневые каталоги")),None)
        if menu is None:
            shell("input","tap","54","105")
        else:
            click(menu)
        nodes=ui()
        folder=next((find(nodes,x) for x in ("Downloads","Загрузки") if find(nodes,x) is not None),None)
        assert folder is not None, labels(nodes)
        click(folder)
        time.sleep(2)
        nodes=ui()
    click(require(nodes,name))

def open_passport():
    nodes=ui()
    click(require(nodes,"Техника"))
    nodes=ui()
    buttons=[x for x in nodes if x.get("text")=="Открыть"]
    assert len(buttons)>1,labels(nodes)
    click(buttons[1])
    click(require(ui(),"Паспорт"))
    nodes=ui()
    require(nodes,"АФ-002 · Кировец К-742")
    return nodes

def select_item(text,direction="down"):
    for _ in range(7):
        nodes=ui()
        item=find(nodes,text)
        if item is not None:
            click(item)
            return
        coords=("410","1210","410","500") if direction=="down" else ("410","500","410","1210")
        shell("input","swipe",*coords,"520")
    raise AssertionError((text,labels(ui())))

print("Android",shell("getprop","ro.build.version.release"),shell("getprop","ro.product.cpu.abi"),flush=True)
shell("svc","wifi","disable")
shell("svc","data","disable")
shell("am","force-stop",app)
launch()
nodes=ui()
require(nodes,"40")
assert find(nodes,"90%") is not None,labels(nodes)
print("Обновлённое приложение запустилось без сети и прочитало парк из базы прежней версии.",flush=True)
shot("01-dashboard-android.png")
open_passport()
shot("04-passport-android.png")
select_item("QR-код машины")
nodes=ui()
require(nodes,"QR-код машины")
shot("06-equipment-qr-android.png")
click(require(nodes,"Поделиться PNG"))
time.sleep(1)
png=next(x for x in shell("run-as",app,"ls","cache").splitlines() if x.startswith("AgroFleet-QR-") and x.endswith(".png"))
data=call("exec-out","run-as",app,"cat","cache/"+png)
assert data.startswith(b"\x89PNG")
print("Сформирован и получен PNG QR для АФ-002.",flush=True)
with tempfile.TemporaryDirectory() as work:
    path=Path(work)/"AgroFleet-demo-QR.png"
    path.write_bytes(data)
    call("push",str(path),"/sdcard/Download/AgroFleet-demo-QR.png")
    sample=root/"artifacts/reports/Примеры_отчётов/01 Реестр сельскохозяйственной техники.pdf"
    call("push",str(sample),"/sdcard/Download/AgroFleet-demo-document.pdf")
back()
back()
back()
click(require(ui(),"Разделы"))
section("QR и поиск машины")
click(require(ui(),"Импорт изображения QR"))
choose_download("AgroFleet-demo-QR.png")
nodes=ui()
require(nodes,"АФ-002 · Кировец К-742")
print("PNG импортирован через штатный проводник Android. QR открыл паспорт АФ-002.",flush=True)
select_item("Документы и фото")
select_item("Выбрать PDF или фото")
choose_download("AgroFleet-demo-document.pdf")
assert any("AgroFleet-demo-document.pdf" in x for x in labels(ui())),labels(ui())
shot("07-attachment-android.png")
print("Демонстрационный PDF прикреплён к паспорту.",flush=True)
back()
back()
section("Настройки")
nodes=ui()
click(require(nodes,"Светлая"))
click(require(ui(),"Тёмная"))
shot("08-dark-theme-android.png")
print("Тёмная тема переключена в настройках.",flush=True)
select_item("Включить и выбрать час")
click(require(ui(),"Включить"))
select_item("Отправить пробное")
log=shell("dumpsys","notification","--noredact")
assert "Напоминания об обслуживании включены." in log
print("Android зарегистрировал локальное пробное уведомление.",flush=True)
