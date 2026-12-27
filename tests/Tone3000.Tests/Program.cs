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
