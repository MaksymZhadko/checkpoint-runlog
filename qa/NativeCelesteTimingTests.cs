using System;
using System.IO;
using System.Linq;

namespace CheckpointDesktop {
    internal static class NativeCelesteTimingTests {
        static int checks;
        static readonly DateTime WrittenAt=new DateTime(2026,12,10,18,0,0,DateTimeKind.Utc);
        static void Test(bool value,string name){if(!value)throw new Exception(name);Console.WriteLine("PASS "+name);checks++;}
        static void Save(string path,int revision,bool chapterOne,bool summit,bool cassette=false){
            string one=chapterOne?"true":"false",seven=summit?"true":"false",tape=cassette?"true":"false";
            File.WriteAllText(path,"<SaveData><Areas>"+
                "<AreaStats ID=\"0\"><Modes><AreaModeStats Completed=\"false\" /></Modes></AreaStats>"+
                "<AreaStats ID=\"1\" Cassette=\""+tape+"\"><Modes><AreaModeStats Completed=\""+one+"\" /></Modes></AreaStats>"+
                "<AreaStats ID=\"7\"><Modes><AreaModeStats Completed=\""+seven+"\" /></Modes></AreaStats>"+
                "</Areas><LastArea ID=\"1\" Mode=\"Normal\" /></SaveData>");
            File.SetLastWriteTimeUtc(path,WrittenAt.AddSeconds(revision));
        }
        public static int Run(){
            checks=0;string folder=Path.Combine(Path.GetTempPath(),"checkpoint-celeste-timing-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
            try {
                string old=Path.Combine(folder,"0.celeste");Save(old,0,true,true,true);
                var reader=new CelesteSaveReader(old);var events=reader.Poll();var flags=events.Where(e=>e.Kind=="FlagComplete").ToArray();
                Test(flags.Select(e=>e.Value).SequenceEqual(new[]{"C01","C07","T01"}),"Celeste first poll still exposes persisted checklist progress");
                Test(flags.All(e=>e.Baseline),"Celeste pre-existing chapter and cassette flags are explicitly baseline observations");
                Test(events.All(e=>e.Kind!="RunFinish"),"Celeste initial completed Summit never finishes a new timer attempt");
                Test(reader.Poll().Count==0,"Celeste unchanged save does not replay baseline observations");
                Save(old,1,false,false,false);reader.Poll();Save(old,2,true,true,true);events=reader.Poll();
                Test(events.All(e=>e.Kind!="FlagComplete"&&e.Kind!="RunFinish"),"Celeste older-save rollback cannot re-earn already observed chapter clears");

                string fresh=Path.Combine(folder,"1.celeste");Save(fresh,3,false,false);
                reader=new CelesteSaveReader(fresh);events=reader.Poll();
                Test(events.All(e=>e.Kind!="FlagComplete"&&e.Kind!="RunFinish"),"Celeste empty progress establishes a baseline without inventing a completion");
                Save(fresh,4,true,false);events=reader.Poll();
                Test(events.Count(e=>e.Kind=="FlagComplete"&&e.Value=="C01"&&!e.Baseline)==1,"Celeste C01 newly cleared after the first poll is current-attempt evidence");
                Test(events.All(e=>e.Kind!="RunFinish"),"Celeste non-Summit chapter clear does not signal run finish");
                Save(fresh,5,true,true,true);events=reader.Poll();
                Test(events.Where(e=>e.Kind=="FlagComplete").All(e=>!e.Baseline),"Celeste later cassette and Summit changes are not tagged as baseline");
                Test(events.Count(e=>e.Kind=="RunFinish"&&!e.Baseline)==1,"Celeste a newly observed Summit clear produces one fresh finish signal");
                reader=new CelesteSaveReader(fresh);events=reader.Poll();
                Test(events.Where(e=>e.Kind=="FlagComplete").All(e=>e.Baseline)&&events.All(e=>e.Kind!="RunFinish"),"Celeste reader reconfiguration does not turn old saves into fresh run events");

                string delayed=Path.Combine(folder,"2.celeste");reader=new CelesteSaveReader(delayed);
                Test(reader.Poll().Count==0,"Celeste missing save leaves baseline uninitialized");
                File.WriteAllText(delayed,"<SaveData><Areas>");
                Test(reader.Poll().Count==0,"Celeste incomplete save write does not establish a progress baseline");
                Save(delayed,6,true,true);events=reader.Poll();
                Test(events.Where(e=>e.Kind=="FlagComplete").All(e=>e.Baseline)&&events.All(e=>e.Kind!="RunFinish"),"Celeste first readable save after an incomplete write is still baseline-only");
            } finally {Directory.Delete(folder,true);}
            return checks;
        }
    }
}
