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
    SqliteConnection Open(){var db=new SqliteConnection(connection);db.Open();return db;}
    static SqliteCommand Cmd(SqliteConnection db,string sql,params object[] args)
    {
        var cmd=db.CreateCommand();cmd.CommandText=sql;
        for(int i=0;i<args.Length;i++)cmd.Parameters.AddWithValue("@p"+i,args[i]);
        return cmd;
    }
    public Accounts(string file)
    {
        connection=new SqliteConnectionStringBuilder{DataSource=file}.ToString();
        dummy=hasher.HashPassword("",Guid.NewGuid().ToString());
        using var db=Open();
        using var setup=Cmd(db,@"CREATE TABLE IF NOT EXISTS users(id TEXT PRIMARY KEY,email TEXT UNIQUE NOT NULL,hash TEXT NOT NULL,customer TEXT UNIQUE);
        CREATE TABLE IF NOT EXISTS sessions(digest TEXT PRIMARY KEY,uid TEXT NOT NULL,expires INTEGER NOT NULL);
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
            using var insert=Cmd(db,"INSERT OR IGNORE INTO users (id,email,hash) VALUES(@p0,@p1,@p2)",id,mail,hasher.HashPassword(mail,login.Password));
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
        using var cmd=Cmd(db,"DELETE FROM sessions WHERE expires<=unixepoch(); INSERT INTO sessions VALUES(@p0,@p1,@p2)",Digest(token),user.Id,end.ToUnixTimeSeconds());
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
        using var cmd=Cmd(db,"SELECT id,email,customer FROM users JOIN sessions ON sessions.uid=users.id WHERE digest=@p0 AND expires>unixepoch()",Digest(token));
        using var r=cmd.ExecuteReader();
        return r.Read()?new(r.GetString(0),r.GetString(1),r.IsDBNull(2)?null:r.GetString(2)):null;
    }
}
