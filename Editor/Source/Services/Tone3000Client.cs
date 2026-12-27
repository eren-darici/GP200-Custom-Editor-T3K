using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Gp200.Replica;

internal sealed record Tone3000Selection(string Format,string Architecture,string Label)
{
    public override string ToString()=>Label;
}
internal sealed record Tone3000Model(long Id,string Name,string Size,string DownloadUrl)
{
    public override string ToString()=>string.IsNullOrWhiteSpace(Size)?Name:$"{Name} · {Size}";
}
internal sealed record Tone3000Tone(long Id,string Title,string Creator,string Gear,string Format);
internal sealed record Tone3000Download(string Path,bool NativeCompatible,string Route);

internal sealed class Tone3000OAuth
{
    internal const string DefaultRedirect="https://localhost/tone3000/callback";
    internal readonly string ClientId,Verifier,State;
    internal readonly Uri Redirect,Authorize;
    internal Tone3000OAuth(string clientId,string redirect,Tone3000Selection selection)
    {
        ClientId=clientId.Trim();
        if(ClientId.Length==0||ClientId.StartsWith("t3k_cs_",StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Enter your TONE3000 publishable key, never a secret key.");
        if(!Uri.TryCreate(redirect.Trim(),UriKind.Absolute,out var callback)||
            (callback.Scheme!="https"&&!(callback.Scheme=="http"&&callback.IsLoopback))||
            !callback.IsLoopback||callback.Query.Length!=0||callback.Fragment.Length!=0||callback.UserInfo.Length!=0)
            throw new ArgumentException("Use a loopback callback URI without query or fragment.");
        Redirect=callback;
        Verifier=Base64Url(RandomNumberGenerator.GetBytes(32));
        State=Base64Url(RandomNumberGenerator.GetBytes(32));
        string challenge=Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(Verifier)));
        var query=new Dictionary<string,string>{
            ["client_id"]=ClientId,["redirect_uri"]=Redirect.AbsoluteUri,["response_type"]="code",
            ["code_challenge"]=challenge,["code_challenge_method"]="S256",["state"]=State,
            ["prompt"]="select_tone",["format"]=selection.Format,["menubar"]="true",["preview"]="true"};
        if(selection.Format=="nam")query["architecture"]=selection.Architecture;
        Authorize=new Uri(Tone3000Client.Api+"oauth/authorize?"+string.Join("&",query.Select(p=>Uri.EscapeDataString(p.Key)+"="+Uri.EscapeDataString(p.Value))));
    }
    internal bool IsCallback(Uri uri)=>uri.Scheme==Redirect.Scheme&&uri.Host.Equals(Redirect.Host,StringComparison.OrdinalIgnoreCase)&&uri.Port==Redirect.Port&&uri.AbsolutePath==Redirect.AbsolutePath&&uri.UserInfo.Length==0;
    internal (string Code,long ToneId) ReadCallback(Uri uri)
    {
        if(!IsCallback(uri))throw new InvalidOperationException("Unexpected OAuth callback.");
        var fields=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var pair in uri.Query.TrimStart('?').Split('&',StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts=pair.Split('=',2);
            if(parts.Length==2&&!fields.TryAdd(Decode(parts[0]),Decode(parts[1])))throw new InvalidOperationException("Invalid OAuth callback.");
        }
        if(!fields.TryGetValue("state",out var state)||state!=State)throw new InvalidOperationException("OAuth state mismatch.");
        if(fields.ContainsKey("error")||fields.GetValueOrDefault("canceled")=="true")throw new OperationCanceledException("TONE3000 selection cancelled or denied.");
        if(!fields.TryGetValue("code",out var code)||string.IsNullOrWhiteSpace(code)||
            !long.TryParse(fields.GetValueOrDefault("tone_id"),NumberStyles.None,CultureInfo.InvariantCulture,out long toneId)||toneId<=0)
            throw new InvalidOperationException("TONE3000 did not return a selected tone.");
        return(code,toneId);
    }
    static string Decode(string value)=>Uri.UnescapeDataString(value.Replace('+',' '));
    static string Base64Url(byte[] bytes)=>Convert.ToBase64String(bytes).TrimEnd('=').Replace('+','-').Replace('/','_');
}

internal sealed class Tone3000Client
{
    internal const string Api="https://www.tone3000.com/api/v1/";
    static readonly HttpClient Http=new(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromMinutes(2)};
    string? token;
    internal async Task AuthorizeAsync(Tone3000OAuth flow,string code,CancellationToken ct)
    {
        Clear();
        using var body=new FormUrlEncodedContent(new Dictionary<string,string>{
            ["grant_type"]="authorization_code",["client_id"]=flow.ClientId,["code"]=code,
            ["redirect_uri"]=flow.Redirect.AbsoluteUri,["code_verifier"]=flow.Verifier});
        using var response=await Http.PostAsync(Api+"oauth/token",body,ct);
        Check(response);
        using var json=JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
        token=Str(json.RootElement,"access_token");
        if(string.IsNullOrEmpty(token))throw new InvalidDataException("No access token returned by TONE3000.");
    }
    internal void Clear()=>token=null;
    internal async Task<Tone3000Tone> ToneAsync(long id,CancellationToken ct)
    {
        using var doc=await GetJson($"tones/{id}",ct);var t=doc.RootElement;
        string creator=t.TryGetProperty("user",out var user)?Str(user,"username"):"";
        return new(id,Str(t,"title"),creator,Str(t,"gear"),Str(t,"format"));
    }
    internal async Task<IReadOnlyList<Tone3000Model>> ModelsAsync(long id,Tone3000Selection selection,CancellationToken ct)
    {
        var models=new List<Tone3000Model>();
        for(int page=1;page<=20;page++)
        {
            string query=$"models?tone_id={id}&page={page}&page_size=100";
            if(selection.Format=="nam")query+="&architecture="+Uri.EscapeDataString(selection.Architecture);
            using var doc=await GetJson(query,ct);
            var root=doc.RootElement;
            foreach(var model in root.GetProperty("data").EnumerateArray())
            {
                if(model.GetProperty("tone_id").GetInt64()!=id)throw new InvalidDataException("Unexpected tone ID in model response.");
                models.Add(new(model.GetProperty("id").GetInt64(),Str(model,"name"),Str(model,"size"),Str(model,"model_url")));
            }
            if(page>=root.GetProperty("total_pages").GetInt32())return models;
        }
        throw new InvalidDataException("Too many models in one tone; choose a smaller pack.");
    }
    internal async Task<Tone3000Download> DownloadAsync(Tone3000Tone tone,Tone3000Model model,CancellationToken ct)
    {
        string ext=tone.Format switch{"nam"=>".nam","ir"=>".wav",_=>throw new NotSupportedException("Only NAM and IR formats are supported.")};
        var uri=new Uri(model.DownloadUrl,UriKind.Absolute);
        // Bearer credentials are sent only to the official API host. CDN redirects receive no credentials.
        if(!IsOfficialHost(uri))throw new InvalidDataException("Model download URL is not an official TONE3000 HTTPS URL.");
        using var request=Authorized(uri);
        using var response=await Http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
        HttpResponseMessage? redirected=null;
        try
        {
            var active=response;
            if((int)response.StatusCode is 301 or 302 or 303 or 307 or 308)
            {
                var target=response.Headers.Location??throw new InvalidDataException("Missing download redirect.");
                if(!target.IsAbsoluteUri)target=new Uri(uri,target);
                if(target.Scheme!="https"||target.UserInfo.Length!=0||target.IsLoopback)throw new InvalidDataException("Unsafe model download redirect.");
                using var next=new HttpRequestMessage(HttpMethod.Get,target);
                redirected=await Http.SendAsync(next,HttpCompletionOption.ResponseHeadersRead,ct);
                active=redirected;
            }
            Check(active);
            const int limit=32*1024*1024;
            if(active.Content.Headers.ContentLength is >limit)throw new InvalidDataException("Model exceeds the 32 MiB download limit.");
            string folder=Path.Combine(AppPaths.Root,"TONE3000",tone.Id.ToString(CultureInfo.InvariantCulture),model.Id.ToString(CultureInfo.InvariantCulture),Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string file=Path.Combine(folder,SafeName(model.Name)+ext);
            try
            {
                await using(var input=await active.Content.ReadAsStreamAsync(ct))
                await using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    byte[] buffer=new byte[65536];int total=0,read;
                    while((read=await input.ReadAsync(buffer,ct))>0)
                    {total+=read;if(total>limit)throw new InvalidDataException("Model exceeds the 32 MiB download limit.");await output.WriteAsync(buffer.AsMemory(0,read),ct);}
                }
                bool native=false;
                if(ext==".nam")
                {
                    using var nam=JsonDocument.Parse(File.ReadAllBytes(file));
                    if(nam.RootElement.ValueKind!=JsonValueKind.Object||!nam.RootElement.TryGetProperty("architecture",out _))throw new InvalidDataException("Downloaded file is not a NAM model.");
                    try{_=A2LiteModel.ReadWeights(file);native=true;}catch(InvalidDataException){}catch(JsonException){}
                }
                else
                {
                    using var wav=File.OpenRead(file);byte[] header=new byte[12];wav.ReadExactly(header);
                    if(!header.AsSpan(0,4).SequenceEqual("RIFF"u8)||!header.AsSpan(8,4).SequenceEqual("WAVE"u8))throw new InvalidDataException("Downloaded file is not a RIFF/WAVE IR.");
                }
                File.WriteAllText(Path.Combine(folder,"source.json"),JsonSerializer.Serialize(new {provider="TONE3000",tone_id=tone.Id,tone.Title,tone.Creator,tone.Gear,tone.Format,model_id=model.Id,model.Name,model.Size},new JsonSerializerOptions{WriteIndented=true}));
                return new(file,native,ext==".wav"?"User IR":native?"Native NAM or SnapTone":"SnapTone conversion (if supported)");
            }
            catch{try{Directory.Delete(folder,true);}catch(IOException){}throw;}
        }
        finally{redirected?.Dispose();}
    }
    async Task<JsonDocument> GetJson(string path,CancellationToken ct)
    {
        using var request=Authorized(new Uri(Api+path));using var response=await Http.SendAsync(request,ct);
        Check(response);return JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
    }
    HttpRequestMessage Authorized(Uri uri)
    {
        if(!IsOfficialHost(uri)||string.IsNullOrEmpty(token))throw new InvalidOperationException("Select and authorize a TONE3000 tone first.");
        var req=new HttpRequestMessage(HttpMethod.Get,uri);req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);return req;
    }
    static bool IsOfficialHost(Uri uri)=>uri.Scheme=="https"&&uri.IsDefaultPort&&uri.UserInfo.Length==0&&(uri.Host=="www.tone3000.com"||uri.Host=="tone3000.com");
    static void Check(HttpResponseMessage response)
    {
        if(!response.IsSuccessStatusCode)throw new HttpRequestException($"TONE3000 request failed (HTTP {(int)response.StatusCode}).");
    }
    static string Str(JsonElement e,string key)=>e.ValueKind==JsonValueKind.Object&&e.TryGetProperty(key,out var v)?v.ValueKind==JsonValueKind.String?v.GetString()??"":v.ValueKind==JsonValueKind.Number?v.GetRawText():"":"";
    static string SafeName(string name)
    {
        string value=new string(name.Select(c=>char.IsAsciiLetterOrDigit(c)||c is ' ' or '-' or '_'?c:'_').Take(60).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(value)?"TONE3000-model":"T3K-"+value;
    }
}
