using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Npgsql;

namespace Tide.Admin;

internal sealed partial class AdminApi
{
    private CookieOptions CookieSettings(DateTimeOffset? expires = null) => new()
    {
        Path = "/api/admin", HttpOnly = true, IsEssential = true,
        SameSite = SameSiteMode.Strict, Secure = _ctx.Request.IsHttps, Expires = expires
    };

    private sealed record Enrollment(string Name, string Role, string Digest, byte[] Secret, DateTimeOffset Until, bool First);
    private sealed record AuthRecord(string PasswordHash, byte[] Otp, string Role, bool Active);

    private async Task<IResult> Authenticate(string method)
    {
        string name = _r.Name.Trim().ToLowerInvariant();
        bool validName = Secure.Name().IsMatch(name);
        async Task<IResult> Deny(int status, string message)
        {
            string actor = validName ? name : "anonymous";
            await store.Log(_id, actor, method, actor, "", "denied", message);
            return Fail(status, message);
        }

        if (!await store.Allowed("addr/" + _ctx.Connection.RemoteIpAddress, 45, 60, Ct) ||
            !await store.Allowed("auth/" + name, 8, 300, Ct))
            return await Deny(429, "请求过多，请稍后重试。");
        if (!validName) return await Deny(400, "用户名应为 3–32 位小写字母、数字、点、短横线或下划线，以字母开头。");
        if (method == "enroll")
        {
            var digest = Secure.Hash(_r.Invite.Trim());
            var fresh = await store.IsFresh(Ct);
            string? role = fresh
                ? Secure.Equal(store.Options.BootstrapDigest, digest) ? "root" : null
                : await store.Data.Sql("""
                    select role from tide_ops.invite where name=$1 and digest=$2 and expires_at>now()
                    """, name, digest).Scalar<string>(Ct);
            if (role == null) return await Deny(403, "初始化凭证或邀请无效、已过期或已使用。");
            byte[] secret = RandomNumberGenerator.GetBytes(20);
            var enrollment = new Enrollment(name, role, digest, secret, DateTimeOffset.UtcNow.AddMinutes(5), fresh);
            var envelope = WebEncoders.Base64UrlEncode(store.Options.Seal(JsonSerializer.SerializeToUtf8Bytes(enrollment), "enroll"));
            await store.Log(_id, name, method, name, "", "success", "已开始绑定动态验证器");
            return Ok(new { enrollment = envelope, secret = Secure.Base32(secret), role, until = enrollment.Until });
        }
        if (method == "activate")
        {
            if (_r.Password.Length < 12 || _r.Password.Trim().Length < 12 || _r.Password.Distinct().Count() < 5 ||
                _r.Password.Equals(name, StringComparison.OrdinalIgnoreCase))
                return await Deny(400, "请使用 12–128 个字符、至少 5 种不同字符的独立密码。");
            Enrollment? enrol;
            try
            {
                enrol = JsonSerializer.Deserialize<Enrollment>(store.Options.Open(WebEncoders.Base64UrlDecode(_r.Enrollment), "enroll"));
            }
            catch (Exception e) when (e is CryptographicException or JsonException or FormatException)
            { enrol = null; }
            if (enrol == null || enrol.Until <= DateTimeOffset.UtcNow || name != enrol.Name)
                return await Deny(403, "绑定已过期，请重新开始。");
            long counter = Secure.Totp(enrol.Secret, _r.Code);
            if (counter < 0) return await Deny(400, "动态验证码无效，请校准时间后重试。");
            var password = Secure.HashPassword(_r.Password);
            var otp = store.Options.Seal(enrol.Secret, "otp/" + name);
            await using var conn = await store.Data.OpenConnectionAsync(Ct);
            await using var tx = await conn.BeginTransactionAsync(Ct);
            if (enrol.First)
            {
                await conn.Sql("lock table tide_ops.account in exclusive mode").Run(Ct);
                if (!Secure.Equal(store.Options.BootstrapDigest, enrol.Digest) ||
                    await conn.Sql("select exists(select 1 from tide_ops.account)").Scalar<bool>(Ct))
                {
                    await tx.RollbackAsync(Ct);
                    return await Deny(409, "首个管理员已存在。");
                }
            }
            else
            {
                int consumed = await conn.Sql("""
                    delete from tide_ops.invite where name=$1 and digest=$2 and role=$3 and expires_at>now()
                    """, name, enrol.Digest, enrol.Role).Run(Ct);
                if (consumed == 0)
                {
                    await tx.RollbackAsync(Ct);
                    return await Deny(409, "邀请已失效，请联系管理员。");
                }
            }
            int changed = await conn.Sql("""
                insert into tide_ops.account(name,role,password_hash,otp,last_counter,last_login)
                values($1,$2,$3,$4,$5,now()) on conflict do nothing
                """, name, enrol.Role, password, otp, counter).Run(Ct);
            if (changed != 1)
            {
                await tx.RollbackAsync(Ct);
                return await Deny(409, "该管理员已初始化。");
            }
            return await Issue(conn, tx, name, enrol.Role, "activate");
        }

        var account = (await store.Data.Sql("""
            select password_hash,otp,role,active from tide_ops.account where name=$1
            """, name).Read(r => new AuthRecord(r.GetString(0), (byte[])r[1], r.GetString(2), r.GetBoolean(3)), Ct)).SingleOrDefault();
        var hash = Secure.HashPassword(_r.Password, account?.PasswordHash);
        const string bad = "用户名、密码或动态验证码无效，已用过的验证码须等待下一轮。";
        if (account is not { Active: true } || !Secure.Equal(hash, account.PasswordHash))
            return await Deny(401, bad);
        long slot = Secure.Totp(store.Options.Open(account.Otp, "otp/" + name), _r.Code);
        if (slot < 0) return await Deny(401, bad);

        await using var connection = await store.Data.OpenConnectionAsync(Ct);
        await using var transaction = await connection.BeginTransactionAsync(Ct);
        string? currentRole = await connection.Sql("""
            update tide_ops.account set last_counter=$2,last_login=now()
            where name=$1 and active and last_counter<$2 and password_hash=$3
            returning role
            """, name, slot, account.PasswordHash).Scalar<string>(Ct);
        if (currentRole == null)
        {
            await transaction.RollbackAsync(Ct);
            return await Deny(401, bad);
        }
        return await Issue(connection, transaction, name, currentRole, "login");
    }

    private async Task<IResult> Issue(NpgsqlConnection conn, NpgsqlTransaction tx, string name, string role, string method)
    {
        var expiresAt = DateTimeOffset.UtcNow.AddHours(8);
        string token = Secure.Token();
        await conn.Sql("delete from tide_ops.session where name=$1", name).Run(Ct);
        await conn.Sql("insert into tide_ops.session(name,digest,expires_at) values($1,$2,$3)",
            name, Secure.Hash(token), expiresAt).Run(Ct);
        await conn.Sql("""
            insert into tide_ops.audit(request_id,actor,action,target,reason,outcome,message,changed)
            values($1,$2,$3,$2,'','success','已通过双因素验证',$4::jsonb)
            """, _id, name, method, Secure.Format(new { role })).Run(Ct);
        await conn.Sql("delete from tide_ops.throttle where bucket=$1", Secure.Hash("auth/" + name)).Run(Ct);
        await tx.CommitAsync(Ct);
        _ctx.Response.Cookies.Append(CookieName, token, CookieSettings(expiresAt));
        return Ok(new { name, role, expiresAt }, "验证成功");
    }
}
