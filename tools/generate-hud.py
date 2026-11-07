from pathlib import Path
import json
r=Path('.')
tabs=['home','style','records','progress','practice','replay','prefs','help']
labels=['Играть','Стиль','Рекорды','Мой прогресс','Тренировка','Реплеи','Настройки','Помощь']
actions={
'home':[('restart','Играть / Перезапуск · !r')],
'style':[('style_auto','Auto · !style auto'),('style_sw','Sideways · !style sw'),('style_hsw','Half-Sideways · !style hsw')],
'records':[('all','За всё время · !top'),('7d','За 7 дней · !weekly'),('prev','← Назад'),('next','Далее →'),('refresh','Обновить')],
'progress':[],
'practice':[('practice','Тренировка · !practice'),('cp','Сохранить · !cp'),('tp','Вернуться · !tp'),('noclip','Полёт · !noclip')],
'replay':[(f'replay_{k}',v) for k,v in [('all','Лидер all · !replay all'),('weekly','Лидер 7d · !replay weekly'),('pb','Мой PB · !replay pb'),('recent','Мой последний финиш · !replay recent 1'),('stop','Отменить свою заявку · !stopreplay')]],
'prefs':[(f'pref_{k}',v) for k,v in [('hidden','Видимость · !hud'),('keys','Ввод · !keys'),('players','Игроки · !hide'),('speed','Скорость · !bhopprefs speed'),('records','Рекорды · !bhopprefs records'),('small','Small · !bhopprefs size small'),('normal','Normal · !bhopprefs size normal'),('large','Large · !bhopprefs size large')]],
'help':[]}
# Keep command alternatives in help/manifest; buttons describe the action itself.
actions={tab:[(key,text.split(' · !',1)[0]) for key,text in items] for tab,items in actions.items()}
actions['prefs']=[(key,{'pref_hidden':'HUD','pref_keys':'Клавиши','pref_players':'Скрыть игроков','pref_speed':'Скорость','pref_records':'Рекорды','pref_small':'Малый','pref_normal':'Обычный','pref_large':'Крупный'}[key]) for key,_ in actions['prefs']]
buttons=['close']+['tab_'+t for t in tabs]+[k for vals in actions.values() for k,_ in vals]
def label(name,cls='Text'):return f'<Label class="{cls}" text="{{s:{name}}}" hittest="false" />'
def button(k,v):return f'<Button id="{k}" class="Action"><Label text="{v}" hittest="false" /></Button>'
def layout(body):return '<root><styles><include src="s2r://panorama/styles/custom_game/bhop_ui.vcss_c" /></styles><Panel class="Outer" hittest="false">'+body+'</Panel></root>\n'
d=r/'addon/panorama/layout/custom_game';d.mkdir(parents=True,exist_ok=True)
(d/'bhop_probe.xml').write_text(layout('<Panel id="Root" class="Menu">'+label('title')+button('close','Закрыть · !bhop')+'</Panel>'),encoding='utf-8',newline='\n')
(d/'bhop_hud.xml').write_text(layout('<Panel id="Root" class="Hud">'+label('context','Context')+'<Panel class="Metrics">'+label('timer','Timer')+'<Panel id="Speed">'+label('speed','Speed')+'</Panel></Panel>'+label('state')+'<Panel id="Records">'+label('records','Context')+'</Panel><Panel id="Keys">'+label('keys','Context')+'</Panel></Panel>'),encoding='utf-8',newline='\n')
(d/'bhop_toast.xml').write_text(layout('<Panel id="Root" class="Toast">'+label('finish','Finish')+label('places')+label('storage','Context')+'</Panel>'),encoding='utf-8',newline='\n')
body='<Panel id="Root" class="Menu"><Panel class="Header">'+label('title','Title')+button('close','Закрыть ×')+'</Panel><Panel class="Tabs">'+''.join(button('tab_'+k,v) for k,v in zip(tabs,labels))+'</Panel>'+label('status','Status')+label('detail','Detail')
for tab in tabs:
 body+=f'<Panel id="section_{tab}" class="Section hidden">'
 if tab in ('records','prefs'):body+='<Panel class="Toolbar">'
 for i,(k,v) in enumerate(actions[tab]):
  if tab=='prefs' and i==5:body+='</Panel>'+label('size_hint','Context')+'<Panel class="Toolbar">'
  body+=button(k,v)
 if tab in ('records','prefs'):body+='</Panel>'
 if tab=='records':body+=label('page','Context')+''.join(f'<Label id="Row_{i}" class="Row hidden" text="{{s:row_{i}}}" hittest="false" />' for i in range(10))
 if tab=='progress':body+='<Panel id="RankCard" class="RankCard hidden"><Panel id="RankIcon" class="RankIcon rank-unranked" />'+label('rank_title','RankTitle')+'</Panel>'
 body+='</Panel>'
body+='</Panel>'
(d/'bhop_menu.xml').write_text(layout(body),encoding='utf-8',newline='\n')
style=r/'addon/panorama/styles/custom_game';style.mkdir(parents=True,exist_ok=True)
(style/'bhop_ui.css').write_text('''.Outer { width: 100%; height: 100%; z-index: 99999; }
.Hud, .Toast, .Menu { visibility: collapse; flow-children: down; background-color: #111b29f5; border-radius: 8px; padding: 16px; }
.Hud.show, .Toast.show, .Menu.show { visibility: visible; }
.hidden { visibility: collapse; }
.Hud { width: 360px; horizontal-align: right; vertical-align: bottom; margin-right: 120px; margin-bottom: 80px; padding: 8px; background-color: #111b29cc; }
.Toast { width: 400px; horizontal-align: center; vertical-align: top; margin-top: 100px; padding: 10px; }
.Menu { width: 900px; horizontal-align: center; vertical-align: center; }
Label { color: #ecf4ff; font-family: Stratum2; font-size: 18px; white-space: normal; }
.Text { width: 100%; }
.Context { font-size: 16px; color: #b9c8db; width: 100%; }
.Hud Label { font-size: 16px; white-space: nowrap; text-overflow: ellipsis; }
.Hud .Context { color: #c7d2e1; }
.Metrics { flow-children: right; width: 100%; }
#Records, #Keys { width: 100%; }
.Hud .Timer { width: 220px; font-size: 32px; font-weight: bold; color: #74e3c0; }
.Hud .Speed { font-size: 18px; color: #b4eaff; vertical-align: center; }
.Title, .Finish { font-size: 26px; font-weight: bold; }
.Toast .Finish { width: 100%; font-size: 22px; white-space: nowrap; text-overflow: ellipsis; }
.Toast .Text { font-size: 16px; }
.Toast .Context { font-size: 14px; }
.Header { flow-children: right; width: 100%; }
.Header .Title { width: fill-parent-flow(1); vertical-align: center; }
.Status { color: #ffd68a; width: 100%; }
.Detail { height: 48px; width: 100%; font-size: 17px; color: #b9c8db; }
.Tabs { flow-children: right; margin-top: 10px; margin-bottom: 10px; }
.Action { background-color: #253b52; padding: 8px; margin: 2px; }
.Action:hover { background-color: #375a75; }
.Action.chosen { background-color: #326255; }
.Action.chosen Label { color: #b8ffe5; }
.Action.muted Label { color: #8999ac; }
.Action Label { font-size: 16px; }
.Section { flow-children: down; width: 100%; }
.Toolbar { flow-children: right; width: 100%; margin-bottom: 8px; }
.Row { height: 29px; width: 100%; white-space: nowrap; text-overflow: ellipsis; }
.training { background-color: #382713f5; }
.size-small { ui-scale: 80%; }
.size-normal { ui-scale: 100%; }
.size-large { ui-scale: 120%; }
''',encoding='utf-8',newline='\n')
with (style/'bhop_ui.css').open('a',encoding='utf-8',newline='\n') as css:
 css.write('.RankCard { flow-children: right; height: 76px; width: 100%; }\n.RankIcon { width: 64px; height: 64px; background-size: 100% 100%; }\n.RankTitle { vertical-align: center; margin-left: 12px; }\n')
 for key in ['unranked','bronze','silver','gold','platinum','diamond','master','legend','royalty','god','champion']:
  css.write(f'.rank-{key} {{ background-image: url("s2r://materials/bhop/ranks/{key}.vtex"); }}\n')
manifest={'classes':sorted(set(__import__('re').findall(r'\.([A-Za-z][\w-]*)', (style/'bhop_ui.css').read_text(encoding='utf-8')))),'events':['OnCustomHudClicked','OnTick','PlayerDeath','PlayerTeam','RoundStart','MapChanged','Disconnect','Unload'],'version':1,'adapter_pin':'255a21761606de58dd9b8cf0270ea545864a6ec7','pool':10,'tabs':tabs,'buttons':buttons,'command_alternatives':{key:'!bhopmenu '+key for key in buttons},'layouts':{}}
import xml.etree.ElementTree as ET,re
for f in sorted(d.glob('*.xml')):
 tree=ET.parse(f)
 manifest['layouts'][f.stem]={'source':f.relative_to(r/'addon').as_posix(),'compiled':f.relative_to(r/'addon').as_posix().replace('.xml','.vxml_c'),'ids':[n.attrib['id'] for n in tree.iter() if 'id' in n.attrib],'variables':re.findall(r'\{s:([^}]+)\}',f.read_text(encoding='utf-8'))}
(r/'addon/contract.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n',encoding='utf-8',newline='\n')
(r/'src/Bhop/Panorama/HudContract.cs').write_text('namespace SharpTimer.Bhop.Panorama;\n// Generated by tools/generate-hud.py; fixed whitelist only.\npublic static class HudContract {\n public static readonly string[] Tabs=['+','.join(json.dumps(t) for t in tabs)+'];\n public static readonly string[] Buttons=['+','.join(json.dumps(b) for b in buttons)+'];\n}\n',encoding='utf-8',newline='\n')

# Native writes are constrained by exactly the same manifest.
cs=r/'src/Bhop/Panorama/HudContract.cs'
code=cs.read_text(encoding='utf-8').rsplit('}',1)[0]
code+=' public static bool Accepts(Write w) => w.Key.Layout switch {\n'
for name,item in manifest['layouts'].items():
 ids=' or '.join(json.dumps(x) for x in item['ids']);vars=' or '.join(json.dumps(x) for x in item['variables']);classes=' or '.join(json.dumps(x) for x in manifest['classes'])
 code+=f' "{name}" => w.Key.Kind switch {{ "var" => w.Key.Target=="Root" && (w.Key.Name is {vars}), "class" => (w.Key.Target is {ids}) && (w.Key.Name is {classes}), "capture" => w.Key.Layout=="bhop_menu" && w.Key.Target=="Root" && w.Key.Name=="", _=>false }},\n'
code+=' _=>false };\n}\n'
cs.write_text(code,encoding='utf-8',newline='\n')
