using System.Net;
using System.Text.Json;
using KuniWhatsThisAsset.Core;
internal static class UsabilityChecks
{
    public static void Run(string output,Action<string,Action> test,Action<bool,string> check)
    {
        test("last update attempt persists manual same-day failures without resetting daily reservation",()=>
        {
            string file=Path.Combine(output,"check-time-"+Guid.NewGuid()+".json");var first=new DateTimeOffset(2026,11,28,1,2,3,TimeSpan.Zero);var now=first;int calls=0;
            using var handler=new FakeUpdateHandler((_,_)=>{calls++;return Task.FromResult(new HttpResponseMessage(calls==3?HttpStatusCode.ServiceUnavailable:HttpStatusCode.OK){Content=new StringContent("[]")});});using var client=new HttpClient(handler);
            var store=new FileUpdateAttemptStore(file);var checker=new UpdateChecker(client,store,()=>now);
            check(checker.LastAttemptAt==null,"New profile already checked");checker.CheckDetailedAsync(new(0,15,0),false).GetAwaiter().GetResult();check(checker.LastAttemptAt==first,"Automatic date missing");
            now=first.AddMinutes(1);checker.CheckDetailedAsync(new(0,15,0),true).GetAwaiter().GetResult();check(new FileUpdateAttemptStore(file).ReadLastAttempt()==now,"Manual date did not persist");
            now=first.AddMinutes(2);var failed=checker.CheckDetailedAsync(new(0,15,0),true).GetAwaiter().GetResult();check(failed.Status==UpdateCheckStatus.Unavailable&&store.ReadLastAttempt()==now,"Failure was not recorded");
            check(checker.CheckDetailedAsync(new(0,15,0),false).GetAwaiter().GetResult().Status==UpdateCheckStatus.Skipped&&calls==3,"Manual attempt reset daily guard");
            var saved=now;store.RecordAttempt(first);check(store.ReadLastAttempt()==saved,"Older concurrent record replaced newer date");
            using var cancelled=new CancellationTokenSource();cancelled.Cancel();checker.CheckDetailedAsync(new(0,15,0),true,cancelled.Token).GetAwaiter().GetResult();check(store.ReadLastAttempt()==saved&&calls==3,"Pre-cancelled check changed date");
        });
        test("legacy and corrupt update date records are read without weakening daily guard",()=>
        {
            string file=Path.Combine(output,"check-legacy-"+Guid.NewGuid()+".json");var now=new DateTimeOffset(2026,11,28,1,2,3,TimeSpan.Zero);
            File.WriteAllText(file,JsonSerializer.Serialize(new{LastAttemptDate=new DateOnly(2026,11,28),AttemptedAtUtc=now}));var store=new FileUpdateAttemptStore(file);check(store.ReadLastAttempt()==now,"Old schema timestamp lost");store.RecordAttempt(now.AddHours(1));check(!store.TryReserve(now.AddHours(2))&&store.ReadLastAttempt()==now.AddHours(1),"Schema update reset daily date");
            File.WriteAllText(file,"broken");check(store.ReadLastAttempt()==null&&!store.TryReserve(now),"Broken state bypassed guard");store.RecordAttempt(now);check(File.ReadAllText(file)=="broken","Timestamp repaired daily guard implicitly");
        });
        test("render approval persists independently and invalidates changed content/statistics",()=>
        {
            string folder=Path.Combine(output,"approval-"+Guid.NewGuid());var store=new RenderApprovalStore(folder);var stats=new ModelStatistics(3,100000,1,10,0,false);string key=new('a',64),other=new('b',64);
            check(!store.IsApproved(key,stats),"Unapproved render skipped warning");store.RecordSuccess(key,stats);check(new RenderApprovalStore(folder).IsApproved(key,stats),"Approval not persisted");
            check(!store.IsApproved(other,stats)&&!store.IsApproved(key,stats with{TriangleCount=100001}),"Changed model reused approval");
            File.WriteAllText(Path.Combine(folder,"render-approvals.json"),"broken");check(!store.IsApproved(key,stats),"Corrupt record skipped warning");store.RecordSuccess(key,stats);check(store.IsApproved(key,stats),"Corrupt approval record could not recover after success");
        });
        test("approval history is bounded and low-load rendering does not create an acknowledgement",()=>
        {
            string folder=Path.Combine(output,"approval-limit-"+Guid.NewGuid());var store=new RenderApprovalStore(folder);var low=new ModelStatistics(3,1,1,1,0,false);string key=new('c',64);store.RecordSuccess(key,low);check(!Directory.Exists(folder),"Low load created approval history");
            Directory.CreateDirectory(folder);var start=DateTimeOffset.UtcNow.AddDays(-2);var entries=Enumerable.Range(0,1000).Select(i=>new{Key=i.ToString("x64"),ApprovedAtUtc=start.AddSeconds(i)}).ToArray();File.WriteAllText(Path.Combine(folder,"render-approvals.json"),JsonSerializer.Serialize(new{Schema=1,Entries=entries}));store.RecordSuccess(key,low with{MaterialCount=10});
            using var json=JsonDocument.Parse(File.ReadAllText(Path.Combine(folder,"render-approvals.json")));check(json.RootElement.GetProperty("Entries").GetArrayLength()==1000,"Approval history exceeded limit");check(!json.RootElement.GetProperty("Entries").EnumerateArray().Any(e=>e.GetProperty("Key").GetString()==new string('0',64)),"Oldest approval not evicted");
        });
        test("load diagnostics use stable codes with inclusive thresholds",()=>
        {
            var low=new ModelStatistics(3,99999,1,9,0,false);check(!ModelRenderPolicy.LoadFindings("a",low).Any(),"Below-threshold model warned");var findings=ModelRenderPolicy.LoadFindings("a",low with{TriangleCount=100000,MaterialCount=10}).ToArray();check(findings.Length==2&&findings.Select(f=>f.Code).Contains(ModelRenderPolicy.PolygonLoadCode)&&findings.Select(f=>f.Code).Contains(ModelRenderPolicy.MaterialLoadCode),"Threshold diagnostics missing");
        });
    }
}
