using Gp200.Replica;
using System.Security.Cryptography;
using System.Text;

static void Assert(bool condition,string description)
{
    if(!condition)throw new Exception("FAIL: "+description);
    Console.WriteLine("PASS: "+description);
}
static void Reject(Action action,string description)
{
    bool rejected=false;try{action();}catch(ArgumentException){rejected=true;}catch(InvalidOperationException){rejected=true;}catch(OperationCanceledException){rejected=true;}
    Assert(rejected,description);
}
var kind=new Tone3000Selection("nam","2","A2");
var flow=new Tone3000OAuth("test-publishable-key",Tone3000OAuth.DefaultRedirect,kind);
string expected=Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(flow.Verifier))).TrimEnd('=').Replace('+','-').Replace('/','_');
Assert(flow.Authorize.Host=="www.tone3000.com","official authorization host");
Assert(flow.Authorize.Query.Contains("code_challenge="+expected),"S256 challenge");
Assert(flow.Authorize.Query.Contains("prompt=select_tone")&&flow.Authorize.Query.Contains("architecture=2"),"select flow and architecture filter");
Assert(!flow.Authorize.Query.Contains(flow.Verifier),"verifier is not in authorization URL");
Uri callback=new(flow.Redirect.AbsoluteUri+"?code=example&tone_id=42&state="+flow.State);
Assert(flow.ReadCallback(callback)==("example",42L),"valid callback");
Reject(()=>flow.ReadCallback(new(flow.Redirect.AbsoluteUri+"?code=x&tone_id=42&state=wrong")),"state mismatch rejected");
Reject(()=>flow.ReadCallback(new(flow.Redirect.AbsoluteUri+"?code=x&tone_id=42&state="+flow.State+"&state="+flow.State)),"duplicate state rejected");
Reject(()=>flow.ReadCallback(new(flow.Redirect.AbsoluteUri+"?canceled=true&state="+flow.State)),"cancelled selection rejected");
Reject(()=>flow.ReadCallback(new("https://example.com/tone3000/callback?code=x&tone_id=42&state="+flow.State)),"foreign callback rejected");
Reject(()=>new Tone3000OAuth("t3k_cs_secret",Tone3000OAuth.DefaultRedirect,kind),"secret key rejected");
Reject(()=>new Tone3000OAuth("public","https://example.com/callback",kind),"non-loopback callback rejected");
Assert(new Tone3000OAuth("public",Tone3000OAuth.DefaultRedirect,kind).State!=flow.State,"fresh state");
Console.WriteLine("All TONE3000 offline OAuth tests passed.");


// Offline local-library tests use disposable synthetic fixtures; no TONE3000 credentials
// or actual GP-200 calls are involved.
string sandbox=Path.Combine(Path.GetTempPath(),"T3K-library-tests-"+Guid.NewGuid().ToString("N"));
string downloads=Path.Combine(sandbox,"downloads"),conversions=Path.Combine(sandbox,"conversions");
Directory.CreateDirectory(downloads);Directory.CreateDirectory(conversions);
try
{
    string Fixture(long toneId,long modelId,string format,byte[] bytes)
    {
        string folder=Path.Combine(downloads,toneId.ToString(),modelId.ToString(),Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,format=="ir"?"test.wav":"test.nam");
        File.WriteAllBytes(path,bytes);
        File.WriteAllText(Path.Combine(folder,"source.json"),System.Text.Json.JsonSerializer.Serialize(new{provider="TONE3000",tone_id=toneId,model_id=modelId,Title="Test tone",Creator="test",Name="Test model",Format=format}));
        return path;
    }
    byte[] nam=Encoding.UTF8.GetBytes("{\"architecture\":\"WaveNet\",\"sample_rate\":44100}");
    string original=Fixture(1,1,"nam",nam);
    _=Fixture(1,1,"nam",nam);
    byte[] wav=new byte[46];"RIFF"u8.CopyTo(wav);System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(4),38);
    "WAVEfmt "u8.CopyTo(wav.AsSpan(8));System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(16),16);
    System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(20),1);System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(22),1);
    System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(24),44100);System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(28),88200);
    System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(32),2);System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(34),16);
    "data"u8.CopyTo(wav.AsSpan(36));System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(40),2);
    _=Fixture(2,2,"ir",wav);_=Fixture(3,3,"ir",Encoding.UTF8.GetBytes("bad file"));
    byte[] clo=new byte[0x2288];"VTSI"u8.CopyTo(clo);
    void Put(int offset,uint value)=>System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(clo.AsSpan(offset),value);
    Put(4,0x1288);Put(0x14,0x1200);Put(0x7c,128);Put(0x80,128);Put(0x84,1024);
    System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(clo.AsSpan(8),CloDocument.Crc(clo.AsSpan(12,0x1288-12)));
    string conversion=Path.Combine(conversions,"job");Directory.CreateDirectory(conversion);
    File.WriteAllBytes(Path.Combine(conversion,"converted.clo"),clo);
    File.WriteAllText(Path.Combine(conversion,"manifest.json"),System.Text.Json.JsonSerializer.Serialize(new{sourceSha256=Convert.ToHexString(SHA256.HashData(nam)),clo="converted.clo",cloSha256=Convert.ToHexString(SHA256.HashData(clo))}));
    var snapshot=Tone3000LocalLibrary.Scan(downloads,conversions);
    Assert(snapshot.Items.Count==3,"library lists NAM, IR and linked CLO; deduplicates repeated downloads");
    Assert(snapshot.Skipped==1,"invalid IR skipped");
    Assert(snapshot.Items.Single(x=>x.Format=="nam").NativeCompatible==false,"non-A2-Lite not labelled native");
    Assert(Tone3000LocalLibrary.Open(snapshot.Items.Single(x=>x.Format=="clo")).Route=="Prepared SnapTone (CLO)","linked CLO can be reopened without conversion");
    var item=snapshot.Items.Single(x=>x.Format=="ir");
    Assert(Tone3000LocalLibrary.Open(item).Route=="User IR","offline IR route");
    File.AppendAllText(item.FilePath,"modified");
    bool altered=false;try{_=Tone3000LocalLibrary.Open(item);}catch(IOException){altered=true;}
    Assert(altered,"changed library file rejected against snapshot hash");
}
finally{Directory.Delete(sandbox,true);}
Console.WriteLine("All TONE3000 offline library tests passed.");
