using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;

namespace MacShell
{
    // An original speech-like contour derived from the supplied kana.
    // No voicebank or recording is embedded. Choose the singer in Piapro Studio.
    internal static class MikuScore
    {
        const int Resolution = 480, Tempo = 112, TalkTempo = 144, Bar = 4 * Resolution;
        const string Ns = "http://www.yamaha.co.jp/vocaloid/schema/vsq4/";
        static readonly Dictionary<string,string> Sounds = Phonemes();

        static Dictionary<string,string> Phonemes()
        {
            var map = new Dictionary<string,string>(StringComparer.Ordinal);
            // Japanese VOCALOID symbols. Each row has a/i/u/e/o in kana order.
            Action<string,string> row = (letters, consonants) => {
                string[] c = consonants.Split(',');
                for (int i=0;i<letters.Length;++i)
                    map[letters[i].ToString()] = (c[i].Length == 0 ? "" : c[i]+" ") + "aiMeo"[i];
            };
            row("あいうえお",",,,,"); row("かきくけこ","k,k',k,k,k"); row("がぎぐげご","g,g',g,g,g");
            row("さしすせそ","s,S,s,s,s"); row("ざじずぜぞ","dz,dZ,dz,dz,dz");
            row("たちつてと","t,tS,ts,t,t"); row("だぢづでど","d,dZ,dz,d,d");
            row("なにぬねの","n,J,n,n,n"); row("はひふへほ",@"h,C,p\,h,h");
            row("ばびぶべぼ","b,b',b,b,b"); row("ぱぴぷぺぽ","p,p',p,p,p");
            row("まみむめも","m,m',m,m,m"); row("らりるれろ","4,4',4,4,4");
            row("やいゆえよ","j,,j,,j"); row("わゐうゑを","w,,,,");
            map["ん"] = @"N\"; map["ゔ"] = "b M";
            foreach (char first in "きぎしじちぢにひびぴみり") {
                string onset = map[first.ToString()].Split(' ')[0];
                for(int i=0;i<4;++i) map[first.ToString()+"ゃゅょぇ"[i]] = onset+" "+"aMoe"[i];
            }
            foreach (string item in new[] {
                "てぃ:t' i","でぃ:d' i","てゅ:t' M","でゅ:d' M","とぅ:t M","どぅ:d M","いぇ:j e",
                "うぃ:w i","うぇ:w e","うぉ:w o","すぃ:s i","ずぃ:dz i","ふぁ:p\\ a","ふぃ:p\\ i",
                "ふぇ:p\\ e","ふぉ:p\\ o","つぁ:ts a","つぃ:ts i","つぇ:ts e","つぉ:ts o",
                "ゔぁ:b a","ゔぃ:b i","ゔぇ:b e","ゔぉ:b o","くぁ:k a","ぐぁ:g a"
            }) map[item.Substring(0,2)] = item.Substring(3);
            return map;
        }

        sealed class Note
        {
            public int Time, Length, Pitch;
            public string Text, Sound;
        }
        static ArgumentException Invalid()
        {
            return new ArgumentException("Введите до 360 знаков хираганой или катаканой. Для пауз используйте пробелы и знаки препинания.");
        }
        static List<Note> Compose(string kana, bool talk=false)
        {
            if (string.IsNullOrWhiteSpace(kana) || kana.Length > 360 || kana.Any(char.IsSurrogate)) throw Invalid();
            string input = new string(kana.Normalize(NormalizationForm.FormKC)
                .Select(c => c>='ァ' && c<='ヴ' ? (char)(c-0x60) : c).ToArray());
            if (input.Length > 360) throw Invalid();
            var notes = new List<Note>();
            int time = 0, position = 0, rest = 0;
            string vowel = null;
            for (int i=0;i<input.Length;++i)
            {
                char c=input[i];
                if (char.IsWhiteSpace(c) || "、。，,.!?…・:;「」『』()".IndexOf(c)>=0)
                {
                    bool end="。.!?\r\n".IndexOf(c)>=0;
                    if (position>0 && c=='?') notes[notes.Count-1].Pitch += talk ? 3 : 2;
                    int pause = talk ? (end ? 380 : char.IsWhiteSpace(c) ? 72 : 190) : (end ? 480 : 180);
                    rest=Math.Max(rest,pause);
                    position=0; vowel=null;
                    continue;
                }
                // A small tsu closes the preceding sound. Leave a mora of silence.
                if (c=='っ') {
                    if (notes.Count==0) throw Invalid();
                    rest+=talk ? 114 : 180; vowel=null; continue;
                }
                string lyric=c.ToString(), sound;
                if (c=='ー') {
                    if (vowel==null) throw Invalid();
                    sound=vowel;
                } else {
                    if (i+1<input.Length && Sounds.ContainsKey(lyric+input[i+1])) lyric+=input[++i];
                    if (!Sounds.TryGetValue(lyric,out sound)) throw Invalid();
                    vowel = c=='ん' ? null : sound.Substring(sound.Length-1);
                }
                // Gentle phrase onset, a small pitch accent for contracted morae
                // and a falling cadence. No template tune or borrowed melody.
                if (notes.Count!=0) time+=rest;
                rest=0;
                int pitch=position==0 ? 62 : 65-Math.Min(3,(position-1)/2);
                if (lyric.Length==2) ++pitch;
                if (c=='ー') pitch=notes[notes.Count-1].Pitch;
                if (c=='ん') --pitch;
                bool last = i+1==input.Length || "。.!?、,\r\n".IndexOf(input[i+1])>=0;
                int len = last ? 360 : c=='ん' ? 180 : 240;
                if (talk)
                {
                    // A manually editable vocal score, not a speech engine. A
                    // short opening rise gives way to gradual phrase declination.
                    pitch = position==0 ? 61 : 63-Math.Min(3,(position-1)/3);
                    if (c=='ー') pitch=notes[notes.Count-1].Pitch;
                    else if (c=='ん') --pitch;
                    bool question = i+1<input.Length && input[i+1]=='?';
                    if (last && !question && c!='ー') pitch-=2;
                    len = c=='ん' ? 94 : c=='ー' ? 162 : lyric.Length==2 ? 154 :
                        "すくしつひ".IndexOf(c)>=0 ? 110 : "あいうえお".IndexOf(c)>=0 ? 122 : 138;
                    if (position==0) len+=12;
                    if (last) len+=question ? 60 : 36;
                }
                notes.Add(new Note { Time=time, Length=len, Pitch=pitch, Text=lyric, Sound=sound });
                time+=len;
                ++position;
            }
            if (notes.Count==0) throw Invalid();
            return notes;
        }
        internal static string Lyrics(string kana)
        {
            return string.Join(" ",Compose(kana).Select(n=>n.Text));
        }
        internal static string Create(string kana)
        {
            return Render(kana,false);
        }
        internal static string Talk(string kana)
        {
            return Render(kana,true);
        }
        static string Render(string kana,bool talk)
        {
            var notes = Compose(kana,talk);
            var last = notes[notes.Count-1];
            var output=new StringBuilder("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n");
            using(var x=XmlWriter.Create(output,new XmlWriterSettings { OmitXmlDeclaration=true, Indent=true }))
            {
                Action<string> open = tag => x.WriteStartElement(tag,Ns);
                Action close = x.WriteEndElement;
                Action<string,object> value = (tag,body) => x.WriteElementString(tag,Ns,Convert.ToString(body,CultureInfo.InvariantCulture));
                Action<string> style = tag => {
                    open(tag);
                    foreach (string key in new[]{"accent","bendDep","bendLen","decay","fallPort","opening","risePort","vibLen","vibType"}) {
                        open("v"); x.WriteAttributeString("id",key);
                        x.WriteString(key=="opening" ? "127" : key=="accent" && talk ? "24" :
                            key=="accent" || key=="decay" ? "50" : "0"); close();
                    }
                    close();
                };
                open("vsq4");
                value("vender","MikuShell"); value("version","4.0.0.3");
                open("vVoiceTable"); open("vVoice");
                value("bs",0); value("pc",0); value("id","0000000000000000"); value("name","Japanese");
                open("vPrm"); foreach (string key in new[]{"bre","bri","cle","gen","ope"}) value(key,0);
                close(); close(); close();
                open("mixer"); open("masterUnit"); value("oDev",0); value("rLvl",0); value("vol",0); close();
                foreach (string unit in new[]{"vsUnit","monoUnit","stUnit"}) {
                    open(unit);
                    if(unit=="vsUnit") value("tNo",0);
                    value("iGin",0);
                    if(unit!="stUnit") { value("sLvl",-898);value("sEnable",0); }
                    value("m",0);value("s",0);if(unit!="stUnit")value("pan",64);
                    value("vol",0);close();
                }
                close();
                open("masterTrack"); value("seqName","MikuShell"); value("comment","Kana");
                value("resolution",Resolution); value("preMeasure",1);
                open("timeSig"); value("m",0);value("nu",4);value("de",4);close();
                open("tempo");value("t",0);value("v",(talk ? TalkTempo : Tempo)*100);close(); close();
                open("vsTrack");value("tNo",0);value("name","Japanese");value("comment","Kana");
                open("vsPart");value("t",Bar);value("playTime",((last.Time+last.Length+Bar-1)/Bar)*Bar);
                value("name","Voice");value("comment","Kana");
                open("sPlug");value("id","ACA9C502-A04B-42b5-B2EB-5CEA36D16FCE");
                value("name","VOCALOID2 Compatible Style");value("version","3.0.0.1");close();
                style("pStyle");
                open("singer");value("t",0);value("bs",0);value("pc",0);close();
                foreach (var n in notes) {
                    open("note");value("t",n.Time);value("dur",n.Length);value("n",n.Pitch);value("v",64);
                    value("y",n.Text);value("p",n.Sound);style("nStyle");close();
                }
                close();close();
                open("monoTrack");close();open("stTrack");close();close();
            }
            return output.ToString();
        }
        static void Delta(Stream s, int ticks)
        {
            if (ticks>=128) DeltaHigh(s,ticks>>7);
            s.WriteByte((byte)(ticks&127));
        }
        static void DeltaHigh(Stream s,int ticks)
        {
            if (ticks>=128) DeltaHigh(s,ticks>>7);
            s.WriteByte((byte)(128|(ticks&127)));
        }
        internal static byte[] Midi(string kana)
        {
            return Sequence(kana,false);
        }
        internal static byte[] TalkMidi(string kana)
        {
            return Sequence(kana,true);
        }
        static byte[] Sequence(string kana,bool talk)
        {
            // SMF type 0. Start at the first audible note. Lyrics are provided
            // separately for hosts that do not import Japanese MIDI meta text.
            var notes=Compose(kana,talk);
            using(var s=new MemoryStream())
            {
                int bpm=talk ? TalkTempo : Tempo;
                int micros=(60000000+bpm/2)/bpm;
                var head = new byte[]{77,84,104,100,0,0,0,6,0,0,0,1,Resolution>>8,Resolution&255,77,84,114,107,0,0,0,0};
                s.Write(head,0,head.Length);
                var tempo=new byte[]{0,255,81,3,(byte)(micros>>16),(byte)(micros>>8),(byte)micros,0,255,88,4,4,2,24,8};
                s.Write(tempo,0,tempo.Length);
                int tick=0;
                foreach(var n in notes) {
                    Delta(s,n.Time-tick);s.WriteByte(144);s.WriteByte((byte)n.Pitch);s.WriteByte(64);
                    Delta(s,n.Length);s.WriteByte(128);s.WriteByte((byte)n.Pitch);s.WriteByte(0);
                    tick=n.Time+n.Length;
                }
                s.Write(new byte[]{0,255,47,0},0,4);
                int length=(int)s.Length-head.Length;
                s.Position=18;
                for(int i=24;i>=0;i-=8)s.WriteByte((byte)(length>>i));
                return s.ToArray();
            }
        }
    }
}
