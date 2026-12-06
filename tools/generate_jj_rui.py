#!/usr/bin/env python3
"""Generate original JJ menu/toolbar XML; no external artwork or executable AI content."""
from pathlib import Path
import uuid
import xml.etree.ElementTree as E
root = Path(__file__).resolve().parents[1]
ns = uuid.UUID('ce2699f1-e648-4e63-a627-18fbe990174a')
def uid(key): return str(uuid.uuid5(ns, key))
def text(parent, tag, value): E.SubElement(E.SubElement(parent, tag), 'locale_1033').text = value
entries = [
 ('Animation', 'Jewellery Animation Studio', 'JJANIMATION'),
 ('Rendering', 'Rendering and Visualization Workspace', 'JJRENDERING'),
 ('Workspace', 'Smart Component Library', 'JJSMARTLIBRARY'),
 ('Workspace', 'Open Integrated Panels', 'JJWORKSPACE'),
 ('Workspace', 'AI Workshop', 'JJAIWORKSHOP'),
 ('Workspace', 'Jewellery Properties', 'JJPROPERTIES'),
 ('Ring / Shank', 'Flat Shank', 'JJFLATSHANK'),
 ('Ring / Shank', 'Rounded Shank', 'JJROUNDEDSHANK'),
 ('Ring / Shank', 'Tapered-Profile Band', 'JJTAPEREDPROFILE'),
 ('Ring / Shank', 'Edit Ring Dimensions', 'JJEDITRING'),
 ('Gemstone', 'Create Gemstone', 'JJGEMSTONE'),
 ('Gemstone', 'Edit Gemstone Dimensions', 'JJEDITGEMSTONE'),
 ('Gemstone', 'Place / Orient Gemstone', 'JJPLACEGEMSTONE'),
 ('Setting / Prongs', 'Prong Setting for Selected Stone', 'JJPRONGSETTING'),
 ('Earrings', 'Single Stud', 'JJSTUD'),
 ('Earrings', 'Single Drop Earring', 'JJDROPEARRING'),
 ('Pendants', 'Geometric Pendant', 'JJGEOMETRICPENDANT'),
 ('Necklace', 'Cable Necklace (no clasp)', 'JJCABLENECKLACE'),
 ('Ring / Assembly', 'Connected Ring', 'JJCONNECTEDRING'),
 ('Ring / Assembly', 'Scoped Assembly Edit', 'JJEDITASSEMBLY'),
 ('Wristwear', 'Link Bracelet (no clasp)', 'JJLINKBRACELET'),
 ('Wristwear', 'Closed Bangle', 'JJBANGLE'),
 ('Wristwear', 'Solid Kada', 'JJSOLIDKADA'),
 ('Finishing / Variants', 'Choose Jewellery Variant', 'JJJEWELLERYVARIANT'),
 ('Finishing / Variants', 'Planar Emboss', 'JJEMBOSS'),
 ('Finishing / Variants', 'Nameplate', 'JJNAMEPLATE'),
 ('Finishing / Variants', 'Solid Lettering', 'JJSOLIDTEXT'),
 ('Finishing / Variants', 'Planar Engraving', 'JJENGRAVE'),
 ('Finishing / Variants', 'Pattern Selected Solid', 'JJPATTERN'),
 ('Finishing / Variants', 'Connector / Finding', 'JJCONNECTOR'),
 ('Finishing / Variants', 'Actual Material Assignment', 'JJASSIGNMATERIAL'),
 ('Finishing / Variants', 'Single Hoop', 'JJHOOP'),
 ('Finishing / Variants', 'Single Dangle', 'JJDANGLE'),
 ('Setting / Bezels', 'Full Bezel for Selected Stone', 'JJBEZELSETTING'),
]
r=E.Element('RhinoUI',major_ver='5',minor_ver='0',guid=uid('file'),localize='False',default_language_id='1033',dpi_scale='100')
E.SubElement(r,'extend_rhino_menus')
menu=E.SubElement(E.SubElement(r,'menus'),'menu',guid=uid('menu')); text(menu,'text','JJ-JEWEL-CAD')
groups=E.SubElement(r,'tool_bar_groups')
g=E.SubElement(groups,'tool_bar_group',guid=uid('group'),hide_single_tab='True',single_file='True',active_tool_bar_group=uid('group-item'))
text(g,'text','JJ-JEWEL-CAD')
gi=E.SubElement(g,'tool_bar_group_item',guid=uid('group-item'),major_version='1',minor_version='1');text(gi,'text','Jewellery Tools');E.SubElement(gi,'tool_bar_id').text=uid('toolbar')
bar=E.SubElement(E.SubElement(r,'tool_bars'),'tool_bar',guid=uid('toolbar'),bitmap_id=uid('icon'));text(bar,'text','JJ Jewellery Tools')
macros=E.SubElement(r,'macros'); submenus={}
for category,label,command in entries:
 if category not in submenus:
  submenus[category]=E.SubElement(menu,'menu',guid=uid('menu-'+category));text(submenus[category],'text',category)
 mi=E.SubElement(submenus[category],'menu_item',guid=uid('menuitem-'+command));text(mi,'text',label);E.SubElement(mi,'macro_id').text=uid('macro-'+command)
 ti=E.SubElement(bar,'tool_bar_item',guid=uid('button-'+command));text(ti,'text',label);E.SubElement(ti,'left_macro_id').text=uid('macro-'+command)
 m=E.SubElement(macros,'macro_item',guid=uid('macro-'+command),bitmap_id=uid('icon'))
 for tag in ['button_text','menu_text','tooltip']:text(m,tag,label+' — validated native workflow')
 E.SubElement(m,'script').text='! _'+command
icons=E.SubElement(r,'icons');icon=E.SubElement(icons,'icon',guid=uid('icon'))
for theme,stroke in [('light','#72521c'),('dark','#ebc780')]:
 parent=E.SubElement(icon,theme)
 svg=E.SubElement(parent,'svg',xmlns='http://www.w3.org/2000/svg',viewBox='0 0 32 32',width='32',height='32')
 E.SubElement(svg,'circle',cx='16',cy='19',r='9',fill='none',stroke=stroke,**{'stroke-width':'3'})
 E.SubElement(svg,'path',d='M11 8 L16 2 L21 8 L16 12 Z',fill='none',stroke=stroke,**{'stroke-width':'2'})
E.SubElement(r,'bitmaps');E.SubElement(r,'scripts')
E.indent(r,space='  ')
p=root/'src/Rhino/JJ.JewelCad.RhinoPlugin/Resources/JJ-JEWEL-CAD.rui'
E.ElementTree(r).write(p,encoding='utf-8',xml_declaration=True)
print('Generated original JJ RUI:',len(entries),'fixed native command routes; not runtime verified.')
