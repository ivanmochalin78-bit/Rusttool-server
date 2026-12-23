using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

var home=Path.GetFullPath(Environment.GetEnvironmentVariable("RT_HOME")??Path.Combine(AppContext.BaseDirectory,"../.."));
var external=Environment.GetEnvironmentVariable("RENDER_EXTERNAL_URL");
var cloud=!string.IsNullOrWhiteSpace(external);
var port=int.Parse(cloud ? Environment.GetEnvironmentVariable("PORT")??"10000" : Environment.GetEnvironmentVariable("RT_PORT")??"51784");
var local="http://127.0.0.1:"+port;
var origin=(Environment.GetEnvironmentVariable("RT_ORIGIN")??external??local).TrimEnd('/');
var url=new Uri(origin);
if((cloud || origin!=local) && (url.Scheme!="https" || url.GetLeftPart(UriPartial.Authority)!=origin))throw new InvalidOperationException("Set an HTTPS origin");
var builder=WebApplication.CreateBuilder(Array.Empty<string>());
builder.WebHost.UseUrls(cloud ? $"http://0.0.0.0:{port}" : local).ConfigureKestrel(o=>{o.AddServerHeader=false;o.Limits.MaxRequestBodySize=8192;});
builder.Logging.ClearProviders();
builder.Services.AddRateLimiter(o=>{
    o.RejectionStatusCode=429;
    o.AddPolicy("auth",ctx=>RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress!.ToString(),
        _=>new FixedWindowRateLimiterOptions{PermitLimit=15,Window=TimeSpan.FromMinutes(1)}));
});
var app=builder.Build();
var storage=Path.Combine(home,"private");
Directory.CreateDirectory(storage);
var databaseUrl=cloud ? Environment.GetEnvironmentVariable("DATABASE_URL") : null;
var accountsEnabled=!cloud || !string.IsNullOrWhiteSpace(databaseUrl);
var accounts=new Accounts(Path.Combine(storage,"members.sqlite"),accountsEnabled?databaseUrl:null);
var billing=new Billing(origin);
var file=Path.Combine(storage,"RUSTTOOL.exe");
app.Use(async(ctx,next)=>{
    var r=ctx.Request;
    if(r.Path=="/healthz" && HttpMethods.IsGet(r.Method)){await ctx.Response.WriteAsync("ok");return;}
    if(cloud && r.Path.StartsWithSegments("/api") && !accountsEnabled)
    {ctx.Response.StatusCode=503;return;}
    if(r.Host.Value!=url.Authority || (HttpMethods.IsPost(r.Method) &&
        (r.Headers["X-Rusttool"]!="1" || (r.Headers.ContainsKey("Origin") && r.Headers.Origin!=origin))))
    {ctx.Response.StatusCode=403;return;}
    ctx.Response.Headers["X-Content-Type-Options"]="nosniff";
    ctx.Response.Headers["Content-Security-Policy"]="default-src 'self'; img-src 'self' blob: data:; style-src 'self' 'unsafe-inline'; font-src 'self' data:; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
    if(r.Path.StartsWithSegments("/api"))ctx.Response.Headers.CacheControl="no-store";
    try{await next();}catch(Exception) when(!ctx.Response.HasStarted){ctx.Response.StatusCode=503;}
});
app.UseRateLimiter();
var site=Path.Combine(home,"site");
void Serve(string name,string type)=>app.MapGet("/"+name,()=>Results.File(Path.Combine(site,name),type,enableRangeProcessing:true));
app.MapGet("/",()=>Results.File(Path.Combine(site,"index.html"),"text/html; charset=utf-8"));
Serve("index.html","text/html; charset=utf-8");
Serve("robots.txt","text/plain; charset=utf-8");
app.MapGet("/googlef6752feec38047e2.html", () => Results.Text("google-site-verification: googlef6752feec38047e2.html", "text/html"));
Serve("sitemap.xml","application/xml; charset=utf-8");
foreach(var name in new[]{"app.js","account.js","config.js"})Serve(name,"text/javascript; charset=utf-8");
Serve("style.css","text/css; charset=utf-8");
var mime=new Dictionary<string,string>{{".css","text/css"},{".png","image/png"},{".jpg","image/jpeg"},{".mp3","audio/mpeg"},{".otf","font/otf"},{".txt","text/plain"}};
foreach(var path in Directory.GetFiles(Path.Combine(site,"assets")))
    if(mime.TryGetValue(Path.GetExtension(path),out var type))Serve("assets/"+Path.GetFileName(path),type);
foreach(var operation in new[]{"register","login"})
{
    app.MapPost("/api/"+operation,(HttpContext c,Login input)=>{
        var user=accounts.Authenticate(input,operation=="register");
        if(user==null)return Results.BadRequest();
        if(operation=="login")accounts.Issue(c,user,input.Remember,url.Scheme=="https");
        return Results.Ok();
    }).RequireRateLimiting("auth");
}
app.MapPost("/api/logout",(HttpContext c)=>{accounts.Revoke(c);return Results.NoContent();});
app.MapGet("/api/account",async(HttpContext c)=>{
    var user=accounts.Read(c);
    if(user==null)return Results.Unauthorized();
    return Results.Ok(new{email=user.Email,active=await billing.Active(user),billing=billing.Ready});
});
app.MapPost("/api/checkout",async(HttpContext c)=>{
    if(accounts.Read(c)==null)return Results.Unauthorized();
    if(!billing.Ready)return Results.StatusCode(503);
    return Results.Ok(new{url=await billing.Start(accounts,c)});
});
app.MapGet("/api/download",async(HttpContext c)=>{
    var user=accounts.Read(c);
    if(user==null)return Results.Unauthorized();
    if(!await billing.Active(user))return Results.StatusCode(403);
    return File.Exists(file)?Results.File(file,"application/octet-stream","RUSTTOOL.exe"):Results.StatusCode(503);
});
if((args.Contains("--open")||args.Contains("--launcher"))&&origin==local){
    void Open()=>System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(args.Contains("--launcher") ? Path.Combine(home,"runtime","launcher","RUSTTOOL.exe") : local+"/"){UseShellExecute=true});
    try{await app.StartAsync();}catch(IOException){
        using var check=new HttpClient();if((await check.GetStringAsync(local+"/")).Contains("<title>RUSTTOOL"))Open();return;
    }
    Open();await app.WaitForShutdownAsync();
}else await app.RunAsync();





