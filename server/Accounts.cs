using System.Data.Common;
using Npgsql;
using Microsoft.Data.Sqlite;
using Microsoft.AspNetCore.Identity;
using System.Security.Cryptography;
using System.Text;
using System.Net.Mail;

record Login(string Email,string Password,bool Remember=false);
record Member(string Id,string Email,string? Customer);
sealed class Accounts
{
    readonly string connection;
    readonly PasswordHasher<string> hasher=new(new Microsoft.Extensions.Options.OptionsWrapper<PasswordHasherOptions>(new(){IterationCount=220000}));
    readonly string dummy;
    readonly bool postgres;
    DbConnection Open()
    {
        DbConnection db=postgres ? new NpgsqlConnection(connection) : new SqliteConnection(connection);
        db.Open();
        return db;
    }
    static string Neon(string value)
    {
        try
        {
            var uri=new Uri(value);
            var pair=uri.UserInfo.Split(':',2);
            if(uri.Scheme is not ("postgres" or "postgresql") || !uri.Host.EndsWith(".neon.tech") ||
                pair.Length!=2 || uri.AbsolutePath.Length<2)throw new FormatException();
            return new NpgsqlConnectionStringBuilder{
                Host=uri.Host,Port=uri.Port>0?uri.Port:5432,Database=Uri.UnescapeDataString(uri.AbsolutePath[1..]),
                Username=Uri.UnescapeDataString(pair[0]),Password=Uri.UnescapeDataString(pair[1]),
                SslMode=SslMode.VerifyFull,MaxPoolSize=10,Timeout=25
            }.ConnectionString;
        }
        catch(Exception){throw new InvalidOperationException("Invalid Neon DATABASE_URL");}
    }
    static DbCommand Cmd(DbConnection db,string sql,params object[] args)
    {
        var cmd=db.CreateCommand();cmd.CommandText=sql;
        for(int i=0;i<args.Length;i++){
            var p=cmd.CreateParameter();
            p.ParameterName="p"+i;
            p.Value=args[i];
            cmd.Parameters.Add(p);
        }
        return cmd;
    }
    public Accounts(string file,string? databaseUrl=null)
    {
        postgres=databaseUrl!=null;
        connection=postgres?Neon(databaseUrl!):new SqliteConnectionStringBuilder{DataSource=file}.ToString();
        dummy=hasher.HashPassword("",Guid.NewGuid().ToString());
        using var db=Open();
        using var setup=Cmd(db,@"CREATE TABLE IF NOT EXISTS users(id TEXT PRIMARY KEY,email TEXT UNIQUE NOT NULL,hash TEXT NOT NULL,customer TEXT UNIQUE);
        CREATE TABLE IF NOT EXISTS sessions(digest TEXT PRIMARY KEY,uid TEXT NOT NULL,expires BIGINT NOT NULL);
        CREATE INDEX IF NOT EXISTS expiry ON sessions(expires);");
        setup.ExecuteNonQuery();
    }
    public Member? Authenticate(Login login,bool create)
    {
        var mail=login.Email?.Trim().ToLowerInvariant();
        if(mail is not {Length:>3 and <=254} || !MailAddress.TryCreate(mail,out var addr)||addr.Address!=mail||!addr.Host.Contains('.')||
            login.Password is not {Length:>=10 and <=128}||string.IsNullOrWhiteSpace(login.Password))return null;
        using var db=Open();
        if(create)
        {
            var id=Guid.NewGuid().ToString("N");
            using var insert=Cmd(db,"INSERT INTO users (id,email,hash) VALUES(@p0,@p1,@p2) ON CONFLICT(email) DO NOTHING",id,mail,hasher.HashPassword(mail,login.Password));
            return insert.ExecuteNonQuery()==1?new(id,mail,null):null;
        }
        using var lookup=Cmd(db,"SELECT id,hash,customer FROM users WHERE email=@p0",mail);
        using var row=lookup.ExecuteReader();
        var found=row.Read();
        if(hasher.VerifyHashedPassword(mail,found?row.GetString(1):dummy,login.Password)==PasswordVerificationResult.Failed||!found)return null;
        return new(row.GetString(0),mail,row.IsDBNull(2)?null:row.GetString(2));
    }
    public void Link(Member m,string id)
    {
        using var db=Open();
        using var cmd=Cmd(db,"UPDATE users SET customer=@p0 WHERE id=@p1 AND customer IS NULL",id,m.Id);
        if(cmd.ExecuteNonQuery()!=1)throw new InvalidOperationException();
    }
    static string Digest(string token)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    public void Issue(HttpContext c,Member user,bool remember,bool secure)
    {
        Revoke(c);
        var token=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var end=DateTimeOffset.UtcNow.AddHours(remember?720:12);
        using var db=Open();
        using var cmd=Cmd(db,"DELETE FROM sessions WHERE expires<=@p3; INSERT INTO sessions VALUES(@p0,@p1,@p2)",Digest(token),user.Id,end.ToUnixTimeSeconds(),DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        cmd.ExecuteNonQuery();
        c.Response.Cookies.Append("rt_session",token,new(){HttpOnly=true,SameSite=SameSiteMode.Lax,Secure=secure,Path="/",Expires=remember?end:null});
    }
    public void Revoke(HttpContext c)
    {
        if(c.Request.Cookies["rt_session"] is not string token)return;
        using var db=Open();
        using var cmd=Cmd(db,"DELETE FROM sessions WHERE digest=@p0",Digest(token));cmd.ExecuteNonQuery();
        c.Response.Cookies.Delete("rt_session",new(){Path="/"});
    }
    public Member? Read(HttpContext c)
    {
        if(c.Request.Cookies["rt_session"] is not {Length:64} token)return null;
        using var db=Open();
        using var cmd=Cmd(db,"SELECT id,email,customer FROM users JOIN sessions ON sessions.uid=users.id WHERE digest=@p0 AND expires>@p1",Digest(token),DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        using var r=cmd.ExecuteReader();
        return r.Read()?new(r.GetString(0),r.GetString(1),r.IsDBNull(2)?null:r.GetString(2)):null;
    }
}

