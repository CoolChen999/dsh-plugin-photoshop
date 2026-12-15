(function(cmd,args){
 var s=stringIDToTypeID;
 function check(ok,msg){if(!ok)throw Error(msg)}
 function property(kind,key){
  var r=new ActionReference();r.putProperty(s('property'),s(key));
  r.putEnumerated(s(kind),s('ordinal'),s('targetEnum'));return executeActionGet(r);
 }
 function presets(){
  var all=property('application','presetManager').getList(s('presetManager')),out=[];
  for(var i=0;i<all.count;i++)if(all.getObjectType(i)==s('brush')){
   var names=all.getObjectValue(i).getList(s('name'));
   for(var j=0;j<names.count;j++)out.push(names.getString(j));
  }
  return out;
 }
 function options(){return property('application','tool').getObjectValue(s('currentToolOptions'))}
 function select(tool,name){
  var d=new ActionDescriptor(),r=new ActionReference();
  if(name)r.putName(s('brush'),name);else r.putClass(s(tool));
  d.putReference(s('null'),r);executeAction(s('select'),d,DialogModes.NO);
 }
 function apply(tool,o){
  var d=new ActionDescriptor(),r=new ActionReference();r.putClass(s(tool));
  d.putReference(s('null'),r);d.putObject(s('to'),s('null'),o);
  executeAction(s('set'),d,DialogModes.NO);
 }
 function kind(g){
  if(g.brush=='erase')return 'eraserTool';
  if(g.brush=='oil'||g.brush=='filbert')return 'wetBrushTool';
  return g.brush=='pencil'?'pencilTool':'paintbrushTool';
 }
 function rgb(hex){var col=new SolidColor();col.rgb.hexValue=hex;return col}
 function token(doc){return doc.id+':'+doc.activeLayer.id}
 function canvas(id){
  var doc=app.activeDocument,l=doc.activeLayer;
  check(token(doc)==id&&l.visible&&!l.isBackgroundLayer&&l.kind==LayerKind.NORMAL&&!l.allLocked&&!l.pixelsLocked&&!l.transparentPixelsLocked,'Check document, layer and locks');
  check(doc.activeChannels.length==3&&doc.mode==DocumentMode.RGB,'Check RGB channels');
  return doc;
 }
 function start(p,groups){
  var n=presets();
  for(var j=0;j<groups.length;j++){
   var g=groups[j],count=0;if(!g.preset)continue;
   for(var i=0;i<n.length;i++)if(n[i]===g.preset)count++;
   check(count==1,'Missing or ambiguous preset: '+g.preset);
  }
  var doc;
  if(p.prior){
   doc=canvas(p.prior);
   check(doc.name==p.title&&Math.round(doc.width.as('px'))==p.width&&Math.round(doc.height.as('px'))==p.height,'Canvas name or dimensions changed');
   var selected=false;try{doc.selection.bounds;selected=true}catch(ignore){}
   check(!selected&&!doc.quickMaskMode,'Selection or quick mask active');
   if(p.fade>=0)doc.activeLayer.opacity=p.fade;
  }else{
   for(var k=0;k<app.documents.length;k++)check(app.documents[k].name!=p.title,'Title already open');
   doc=app.documents.add(UnitValue(p.width,'px'),UnitValue(p.height,'px'),72,p.title,NewDocumentMode.RGB,DocumentFill.WHITE);
  }
  if(!p.sameLayer){var layer=doc.artLayers.add();layer.name=p.layer}
  return token(doc);
 }
 // COM creates a new ExtendScript context per call. Keep the descriptors in the caller.
 function pack(o){
  var a=o.toStream(),v=[];
  for(var i=0;i<a.length;i++)v.push(('0'+a.charCodeAt(i).toString(16)).slice(-2));
  return v.join('');
 }
 function unpack(v){
  var d=new ActionDescriptor();
  d.fromStream(v.replace(/../g,function(h){return String.fromCharCode(parseInt(h,16))}));return d;
 }
 function snapshot(groups){
  var orig=app.currentTool,b=[orig,app.foregroundColor.rgb.hexValue,app.backgroundColor.rgb.hexValue],seen={};
  try{
   for(var i=0;i<groups.length;i++){
    var t=kind(groups[i]);if(seen[t])continue;
    select(t);b.push(t,pack(options()));seen[t]=true;
   }
  }finally{if(orig!=app.currentTool)select(orig)}
  return b.join('|');
 }
 function restore(data){
  var a=data.split('|'),errs=[];
  for(var i=3;i<a.length;i+=2){
   try{select(a[i]);apply(a[i],unpack(a[i+1]))}catch(e){errs.push(a[i])}
  }
  if(app.currentTool!=a[0])select(a[0]);
  app.foregroundColor=rgb(a[1]);app.backgroundColor=rgb(a[2]);
  check(!errs.length,'Check restored brush settings: '+errs.join(','));
 }
 function brush(g){
  var name=kind(g);select(name);if(g.preset)select(null,g.preset);
  check(app.currentTool==name,'Incompatible preset '+g.preset+' switched to '+app.currentTool);
  var o=options(),key=s('brush'),tip=o.getObjectValue(key),cls=o.getObjectType(key);
  tip.putUnitDouble(s('diameter'),s('pixelsUnit'),g.size);o.putObject(key,cls,tip);
  o.putInteger(s('opacity'),g.opacity);
  if(o.hasKey(s('flow')))o.putInteger(s('flow'),g.flow);
  if(o.hasKey(s('smooth')))o.putInteger(s('smooth'),0);
  if(o.hasKey(s('smoothingValue')))o.putDouble(s('smoothingValue'),0);
  if(name=='wetBrushTool'){
   o.putBoolean(s('autoFill'),true);o.putBoolean(s('autoClean'),true);
   o.putBoolean(s('loadSolidColorOnly'),true);o.putBoolean(s('sampleAllLayers'),false);
   o.putDouble(s('wetness'),g.wet);o.putDouble(s('dryness'),g.load);o.putDouble(s('mix'),g.mix);
  }
  apply(name,o);
  if(name!='eraserTool')app.foregroundColor=rgb(g.color);
  var actual=options();
  check(Math.abs(actual.getObjectValue(key).getUnitDoubleValue(s('diameter'))-g.size)<.1,'Size mismatch');
  return name;
 }
 function view(doc,z,dpi){
  var d=new ActionDescriptor();d.putDouble(s('x'),doc.width.as('px')*.5*z/dpi);d.putDouble(s('y'),doc.height.as('px')*.5*z/dpi);d.putDouble(s('z'),z);
  d.putBoolean(s('resize'),false);d.putBoolean(s('animate'),false);executeAction(s('setPanZoom'),d,DialogModes.NO);
  return viewport().join(';');
 }
 function viewport(){
  var b=property('document','viewInfo').getObjectValue(s('viewInfo')).getObjectValue(s('activeView')).getObjectValue(s('globalBounds'));
  var v=[b.getDouble(s('left')),b.getDouble(s('top')),b.getDouble(s('right')),b.getDouble(s('bottom'))];
  var t=property('document','viewTransform').getList(s('viewTransform'));
  for(var j=0;j<6;j++)v.push(t.getDouble(j));return v;
 }
 function save(doc,path){
  var bounds=doc.activeLayer.bounds;
  check(bounds[2].as('px')>bounds[0].as('px'),'Empty paint layer');
  var file=new File(path+'.psd'),png=new File(path+'.png');
  check(!file.exists&&!png.exists,'Output already exists');
  var o=new PhotoshopSaveOptions();o.layers=true;o.embedColorProfile=true;
  doc.saveAs(file,o,true,Extension.LOWERCASE);
  var p=new PNGSaveOptions();p.interlaced=false;p.compression=3;
  doc.saveAs(png,p,true,Extension.LOWERCASE);
 }
 try{
  if(cmd=='list')return 'OK|'+presets().join('\n');
  if(cmd=='start')return 'OK|'+start(args[0],args[1]);
  if(cmd=='restore'){restore(args[0]);return 'OK|'}
  var doc=canvas(args[0]);
  if(cmd=='snapshot')return 'OK|'+snapshot(args[1]);
  if(cmd=='view')return 'OK|'+view(doc,args[1],args[2]);
  if(cmd=='viewport')return 'OK|'+viewport().join(';');
  if(cmd=='tool'){select(args[1]);return 'OK|'+app.currentTool}
  if(cmd=='zoomout'){
   var target=args[1],zdpi=args[2],v=viewport();
   for(var zi=0;zi<24&&zdpi/v[4]>target;zi++){
    app.runMenuItem(charIDToTypeID('ZmOt'));v=viewport();
   }
   return 'OK|'+v.join(';');
  }
  if(cmd=='brush')return 'OK|'+brush(args[1]);
  if(cmd=='save'){save(doc,args[1]);return 'OK|'}
  check(app.currentTool==args[1],'Tool changed');
  check(cmd=='verify','Unknown operation');
  var v=viewport();
  for(var i=0;i<v.length;i++)check(Math.abs(args[2][i]-v[i])<0.001,'View changed');
  return 'OK|';
 }catch(e){return 'ERR '+cmd+' '+e.line+' '+e.message}
})
