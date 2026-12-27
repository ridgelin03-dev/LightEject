// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;
class Package {
 const string Lib="msi.dll";
 [DllImport(Lib,CharSet=CharSet.Unicode)]static extern uint MsiOpenDatabaseW(string path,IntPtr mode,out uint db);
 [DllImport(Lib)]static extern uint MsiCloseHandle(uint obj);
 [DllImport(Lib)]static extern uint MsiDatabaseCommit(uint db);
 [DllImport(Lib,CharSet=CharSet.Unicode)]static extern uint MsiDatabaseImportW(uint db,string folder,string file);
 [DllImport(Lib,CharSet=CharSet.Unicode)]static extern uint MsiDatabaseOpenViewW(uint db,string sql,out uint view);
 [DllImport(Lib)]static extern uint MsiViewExecute(uint view,uint rec);
 [DllImport(Lib)]static extern uint MsiViewFetch(uint view,out uint rec);
 [DllImport(Lib)]static extern uint MsiRecordDataSize(uint rec,uint field);
 [DllImport(Lib)]static extern uint MsiCreateRecord(uint fields);
 [DllImport(Lib,CharSet=CharSet.Unicode)]static extern uint MsiRecordSetStreamW(uint rec,uint field,string path);
 [DllImport(Lib,CharSet=CharSet.Unicode)]static extern uint MsiGetSummaryInformationW(uint db,string path,uint count,out uint summary);
 [DllImport(Lib,CharSet=CharSet.Unicode)]static extern uint MsiSummaryInfoSetPropertyW(uint summary,uint key,uint vt,int num,IntPtr time,string val);
 [DllImport(Lib)]static extern uint MsiSummaryInfoPersist(uint summary);
 [DllImport(Lib,CharSet=CharSet.Unicode)]static extern uint MsiRecordGetStringW(uint rec,uint field,StringBuilder val,ref uint len);
 [DllImport(Lib)]static extern uint MsiRecordReadStream(uint rec,uint field,byte[] buf,ref uint size);
 static uint db,info;
 static string dir,stage;
 static void Ok(uint n,string msg){if(n!=0)throw new Exception(msg+" ("+n+")");}
 static void Table(string table,string fields,string types,string pk,params string[] rows){
   var file=table+".idt";
   var lines=new[]{fields.Replace(' ','\t'),types.Replace(' ','\t'),table+"\t"+pk.Replace(' ','\t')}.Concat(rows.Select(x=>x.Replace('~','\t')));
   File.WriteAllText(Path.Combine(stage,file),string.Join("\r\n",lines)+"\r\n",Encoding.GetEncoding(936));
   Ok(MsiDatabaseImportW(db,stage,file),table);
 }
 static void Str(uint code,string value){Ok(MsiSummaryInfoSetPropertyW(info,code,30,0,IntPtr.Zero,value),"property "+code);}
 static void Num(uint code,int n){Ok(MsiSummaryInfoSetPropertyW(info,code,code==1?2u:3u,n,IntPtr.Zero,null),"number "+code);}
 static void Blob(string sql,string file){
   uint v,r=MsiCreateRecord(1);
   Ok(MsiDatabaseOpenViewW(db,sql,out v),"open "+sql);
   Ok(MsiRecordSetStreamW(r,1,file),"stream");
   Ok(MsiViewExecute(v,r),"add "+file);MsiCloseHandle(v);MsiCloseHandle(r);
 }
 static void Build(string target){
   string source=Path.Combine(dir,"LightEject.exe");
   if(!File.Exists(source))throw new Exception("Build LightEject.exe first");
   string payload=Path.Combine(stage,"MainExe");File.Copy(source,payload);
   string cab=Path.Combine(stage,"app.cab");
   using(var p=Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"makecab.exe"),"/D CompressionType=MSZIP MainExe app.cab"){WorkingDirectory=stage,UseShellExecute=false,CreateNoWindow=true})){
      if(!p.WaitForExit(20000)||p.ExitCode!=0)throw new Exception("CAB creation failed");
   }
   Ok(MsiOpenDatabaseW(target,new IntPtr(3),out db),"create");
   try{
    File.WriteAllText(Path.Combine(stage,"page.idt"),"\r\n\r\n936\t_ForceCodepage\r\n",Encoding.ASCII);
    Ok(MsiDatabaseImportW(db,stage,"page.idt"),"code page");
    Ok(MsiGetSummaryInformationW(db,null,15,out info),"summary");
    Num(1,936);Str(2,"Installation Database");Str(3,"LightEject 2.0 RC1");Str(4,"LightEject");
    Str(7,"x64;2052");Str(9,Guid.NewGuid().ToString("B").ToUpperInvariant());Num(14,500);Num(15,10);Str(18,"LightEject build");Num(19,2);
    Ok(MsiSummaryInfoPersist(info),"save summary");MsiCloseHandle(info);
    Table("Property","Property Value","s72 l0","Property",
       "ProductCode~{225F2288-80AC-4698-B739-7CDB53B127CA}","ProductName~轻退 2.0 RC1",
       "UpgradeCode~{065508E3-9D9D-433A-9962-081D61F21418}","ProductVersion~2.0.0","Manufacturer~LightEject",
       "ProductLanguage~2052","INSTALLLEVEL~1","ARPNOMODIFY~1","ARPPRODUCTICON~LightEject.ico");
    Table("Directory","Directory Directory_Parent DefaultDir","s72 S72 l255","Directory",
       "TARGETDIR~~SourceDir","LocalAppDataFolder~TARGETDIR~.","AppPrograms~LocalAppDataFolder~Programs",
       "APPFOLDER~AppPrograms~LIGHTEJE|LightEject","ProgramMenuFolder~TARGETDIR~.");
    Table("Component","Component ComponentId Directory_ Attributes Condition KeyPath","s72 S38 s72 i2 S255 S72","Component",
       "App~{30E10AA8-5CE2-4CE3-BF76-3F9B4954E644}~APPFOLDER~260~~UserMarker");
    Table("Feature","Feature Feature_Parent Title Description Display Level Directory_ Attributes","s38 S38 L64 L255 I2 i2 S72 i2","Feature",
       "Main~~轻退~移动硬盘安全弹出~1~1~APPFOLDER~0");
    Table("FeatureComponents","Feature_ Component_","s38 s72","Feature_ Component_","Main~App");
    Table("Registry","Registry Root Key Name Value Component_","s72 i2 l255 L255 L0 s72","Registry",
       @"UserMarker~1~Software\LightEject~Installed~#1~App");
    Table("File","File Component_ FileName FileSize Version Language Attributes Sequence","s72 s72 l255 i4 S72 S20 I2 i2","File",
       "MainExe~App~LIGHTEJE.EXE|LightEject.exe~"+new FileInfo(source).Length+"~2.0.0.1~0~16384~1");
    Table("Media","DiskId LastSequence DiskPrompt Cabinet VolumeLabel Source","i2 i2 L64 S255 S32 S72","DiskId","1~1~~#app.cab~~");
    Table("Shortcut","Shortcut Directory_ Name Component_ Target Arguments Description Hotkey Icon_ IconIndex ShowCmd WkDir","s72 s72 l128 s72 s72 S255 L255 I2 S72 I2 I2 S72","Shortcut",
       "Launch~ProgramMenuFolder~LIGHTEJE|轻退~App~[#MainExe]~~移动硬盘安全弹出~~LightEject.ico~0~1~APPFOLDER");
    Table("RemoveFile","FileKey Component_ FileName DirProperty InstallMode","s72 s72 L255 s72 i2","FileKey","CleanFolder~App~~APPFOLDER~2");
    Table("AdminExecuteSequence","Action Condition Sequence","s72 S255 I2","Action","CostInitialize~~800","FileCost~~900","CostFinalize~~1000","InstallValidate~~1400","InstallInitialize~~1500","InstallAdminPackage~~3900","InstallFiles~~4000","InstallFinalize~~6600");
    Table("InstallExecuteSequence","Action Condition Sequence","s72 S255 I2","Action",
       "CostInitialize~~800","FileCost~~900","CostFinalize~~1000","InstallValidate~~1400","InstallInitialize~~1500",
       "ProcessComponents~~1600","UnpublishFeatures~~1800","RemoveShortcuts~~3200","RemoveRegistryValues~~2600",
       "RemoveFiles~~3500","RemoveFolders~~3600","CreateFolders~~3700","InstallFiles~~4000","CreateShortcuts~~4500",
       "WriteRegistryValues~~5000","RegisterUser~~6000","RegisterProduct~~6100","PublishFeatures~~6300","PublishProduct~~6400","InstallFinalize~~6600");
    uint view;Ok(MsiDatabaseOpenViewW(db,"CREATE TABLE "+Q("Icon")+" ("+Q("Name")+" CHAR(72) NOT NULL, "+Q("Data")+" OBJECT NOT NULL PRIMARY KEY "+Q("Name")+")",out view),"create icon");
    Ok(MsiViewExecute(view,0),"icon table");MsiCloseHandle(view);
    Blob("INSERT INTO "+Q("Icon")+" ("+Q("Name")+", "+Q("Data")+") VALUES ('LightEject.ico', ?)",Path.Combine(dir,"app.ico"));
    Blob("INSERT INTO "+Q("_Streams")+" ("+Q("Name")+", "+Q("Data")+") VALUES ('app.cab', ?)",cab);
    Ok(MsiDatabaseCommit(db),"commit");
   }finally{MsiCloseHandle(db);}
 }
 static string Q(string val){return ((char)96)+val+((char)96);}
 static void Confirm(string col,string table,string key,string id,string expected){
    uint v,r;Ok(MsiDatabaseOpenViewW(db,"SELECT "+Q(col)+" FROM "+Q(table)+" WHERE "+Q(key)+"='"+id+"'",out v),"read "+table);
    Ok(MsiViewExecute(v,0),"execute query");Ok(MsiViewFetch(v,out r),"row "+id);
    if(expected!=null){
       var buf=new StringBuilder(256);uint len=256;Ok(MsiRecordGetStringW(r,1,buf,ref len),"read string");
       if(buf.ToString()!=expected)throw new Exception("Wrong value: "+buf);
    }else{
       uint size=MsiRecordDataSize(r,1);if(size<1024)throw new Exception("missing stream");
       byte[] bytes=new byte[size];Ok(MsiRecordReadStream(r,1,bytes,ref size),"read cabinet");
       if(!bytes.SequenceEqual(File.ReadAllBytes(Path.Combine(stage,"app.cab"))))throw new Exception("cabinet mismatch");
    }
    MsiCloseHandle(r);MsiCloseHandle(v);
 }
 static int Main(){
    try{
        dir=Directory.GetCurrentDirectory();stage=Directory.CreateDirectory(Path.Combine(dir,"obj-"+Guid.NewGuid().ToString("N").Substring(0,8))).FullName;
        var target=Path.Combine(stage,"LightEject.msi");Build(target);
        Ok(MsiOpenDatabaseW(target,IntPtr.Zero,out db),"open msi");
        try{
            Confirm("Value","Property","Property","ProductName","轻退 2.0 RC1");
            Confirm("Target","Shortcut","Shortcut","Launch","[#MainExe]");
            Confirm("Data","_Streams","Name","app.cab",null);
            Confirm("FileName","File","File","MainExe","LIGHTEJE.EXE|LightEject.exe");
        }finally{MsiCloseHandle(db);}
        File.Copy(target,Path.Combine(dir,"LightEject.msi"),true);
        Console.WriteLine("MSI verified. Staging directory: "+stage);return 0;
    }catch(Exception ex){Console.Error.WriteLine(ex.Message);return 1;}
 }
}
