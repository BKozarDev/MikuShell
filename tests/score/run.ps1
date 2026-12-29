# No editor or voicebank needed. Supply a local vsq4.xsd with -Schema if available.
param([string]$Schema,[string]$Out = "$PSScriptRoot\..\..\build\score-tests")
$ErrorActionPreference = 'Stop'
$source = (Resolve-Path "$PSScriptRoot\..\..\src\MikuScore.cs").Path
$vswhere = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$csc = & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\Current\Bin\Roslyn\csc.exe' | Select-Object -First 1
if (!$csc) { throw 'Visual Studio Build Tools are required' }
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$Out = (Resolve-Path -LiteralPath $Out).Path
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs = 'mscorlib','System','System.Core','System.Xml' | ForEach-Object { "/r:$fw\$_.dll" }
$test = @'
using System;
using System.IO;
using System.Text;
using System.Xml;
using System.Linq;
using MacShell;
static class Probe
{
    static int checks;
    static void Check(bool ok,string what)
    {
        if (!ok) throw new Exception(what);
        checks++;
    }
    static int Variable(byte[] smf,ref int p)
    {
        int v=0;
        do { v=(v<<7)|(smf[p]&127); } while(smf[p++]>=128);
        return v;
    }
    static int Field(XmlElement e,string tag) { return int.Parse(e[tag].InnerText); }
    static void Score(string input,string lyrics,string schema,bool talk=false)
    {
        const string ns="http://www.yamaha.co.jp/vocaloid/schema/vsq4/";
        var doc=new XmlDocument {XmlResolver=null};
        using(var stream=new MemoryStream(Encoding.UTF8.GetBytes(talk ? MikuScore.Talk(input) : MikuScore.Create(input)))) doc.Load(stream);
        if (schema!=null) {
            doc.Schemas.XmlResolver=null;
            using(var reader=XmlReader.Create(schema,new XmlReaderSettings {XmlResolver=null,DtdProcessing=DtdProcessing.Prohibit}))
                doc.Schemas.Add(ns,reader);
            doc.Validate(null);
        }
        var root=doc.DocumentElement;
        Check(root.LocalName=="vsq4" && root.NamespaceURI==ns,"namespace");
        Check(string.Join(" ",root.ChildNodes.OfType<XmlElement>().Select(n=>n.LocalName))==
            "vender version vVoiceTable mixer masterTrack vsTrack monoTrack stTrack","root sequence");
        int bpm=talk ? 144 : 112;
        Check(Field(root["masterTrack"],"resolution")==480 && Field(root["masterTrack"]["tempo"],"v")==bpm*100,"timebase");
        var part=root["vsTrack"]["vsPart"];
        Check(Field(part,"t")==1920 && Field(part["singer"],"bs")==0,"part");
        var notes=part.GetElementsByTagName("note",ns).OfType<XmlElement>().ToArray();
        Check(MikuScore.Lyrics(input)==lyrics && string.Join(" ",notes.Select(n=>n["y"].InnerText))==lyrics,"lyrics");
        byte[] midi=talk ? MikuScore.TalkMidi(input) : MikuScore.Midi(input);
        Check((midi[26]<<16|midi[27]<<8|midi[28])==(60000000+bpm/2)/bpm,"MIDI tempo");
        Check(Encoding.ASCII.GetString(midi,0,4)=="MThd" && Encoding.ASCII.GetString(midi,14,4)=="MTrk","SMF chunks");
        Check(midi[9]==0 && midi[11]==1 && midi[12]*256+midi[13]==480,"SMF format");
        Check((midi[18]<<24|midi[19]<<16|midi[20]<<8|midi[21])==midi.Length-22,"track size");
        int p=37,time=0;
        foreach(var n in notes) {
            int wait=Variable(midi,ref p);
            Check(Field(n,"t")==time+wait && Field(n,"dur")>0 && n["p"].InnerText.Length>0,"timing");
            Check(midi[p++]==144 && midi[p++]==Field(n,"n") && midi[p++]==64,"on");
            int length=Variable(midi,ref p);
            Check(length==Field(n,"dur") && midi[p++]==128 && midi[p++]==Field(n,"n") && midi[p++]==0,"off");
            time+=wait+length;
        }
        Check(p==midi.Length-4 && midi[p+2]==47 && time<=Field(part,"playTime"),"end");
        if (talk) {
            Check(notes.Select(n=>Field(n,"dur")).Distinct().Count()>1 && notes.All(n=>Field(n,"dur")<240),"speech timing");
            Check(notes.All(n=>n["nStyle"].ChildNodes.OfType<XmlElement>().Any(x=>x.GetAttribute("id")=="vibLen" && x.InnerText=="0")),"no vibrato");
            int last=notes.Length-1;
            if(input.EndsWith("？")) Check(Field(notes[last],"n")>Field(notes[last-1],"n"),"rising question");
            if(input.EndsWith("。")) Check(Field(notes[last],"n")<Field(notes[last-1],"n"),"statement cadence");
            if(input=="きゅっと、みて！")
                Check(Field(notes[1],"t")-Field(notes[0],"dur")==114 &&
                    Field(notes[2],"t")-Field(notes[1],"t")-Field(notes[1],"dur")==190,"speech rests");
        }
        else if(input=="きゅっと、みて！") Check(Field(notes[1],"t")==420 && Field(notes[2],"t")==960,"closure and comma");
        if(input=="ケーキ") Check(notes[1]["p"].InnerText=="e","long vowel");
    }
    static int Main(string[] args)
    {
        try {
            string schema=args.FirstOrDefault();
            Score("きゅっと、みて！","きゅ と み て",schema);
            Score("ケーキ","け ー き",schema);
            Score("みゅう、しゃしん？","みゅ う しゃ し ん",schema);
            Score("いま、できたよ。","い ま で き た よ",schema);
            Score("きゅっと、みて！","きゅ と み て",schema,true);
            Score("ケーキ","け ー き",schema,true);
            Score("できたよ。","で き た よ",schema,true);
            Score("できたよ？","で き た よ",schema,true);
            foreach(string bad in new[]{null,"","。","ー","っ","ぁ","んー","<xml>","漢字",new string('あ',361)}) {
                bool rejected=false;
                try { MikuScore.Create(bad); } catch(ArgumentException) { rejected=true; }
                Check(rejected,"reject input");
            }
            Console.WriteLine("Score OK: {0} VSQX4, MIDI and kana checks ({1})",checks,schema==null?"structure only":"XSD validated");
            return 0;
        } catch(Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
'@
[IO.File]::WriteAllText("$Out\Probe.cs",$test,[Text.UTF8Encoding]::new($false))
& $csc /nologo /noconfig /nostdlib+ /codepage:65001 /langversion:7.3 /platform:x64 /target:exe "/out:$Out\ScoreChecks.exe" $refs $source "$Out\Probe.cs"
if ($LASTEXITCODE) { throw 'Score test compilation failed' }
if ($Schema) { & "$Out\ScoreChecks.exe" (Resolve-Path -LiteralPath $Schema).Path }
else { & "$Out\ScoreChecks.exe" }
if ($LASTEXITCODE) { throw "Score test failed ($LASTEXITCODE)" }
