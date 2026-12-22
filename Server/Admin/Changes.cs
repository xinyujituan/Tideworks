using Microsoft.AspNetCore.Http;
using Npgsql;

namespace Tide.Admin;

internal sealed partial class AdminApi
{
    private sealed record Review(string Summary, object? Before, object? After, string? Error = null);
    private static Review Invalid(string error) => new("", null, null, error);
    private static bool RoleName(string s) => s is "reader" or "support" or "operator" or "engineer" or "root";
    private string Fingerprint(Review review) => Secure.Hash(Secure.Format(new
    {
        _r.Action, _r.Target, _r.Reason, _r.Text, _r.Reference, _r.Value, _r.Policy, _r.Catalog, review
    }));

    private async Task<IResult> Reject(string message, int status = 409)
    {
        await store.Log(_id, _actor.Name, _r.Action, _r.Target, _r.Reason, "rejected", message);
        return Fail(status, message);
    }

    private async Task<IResult> Preview()
    {
        if (!await store.Allowed("preview/" + _actor.Name, 60, 60, Ct))
            return await Reject("预览操作过于频繁，请稍后重试。", 429);
        var review = await ReviewChange();
        if (review.Error != null) return await Reject(review.Error, 400);
        var ticket = Secure.Token();
        await store.Data.Sql("""
            insert into tide_ops.confirmation(digest,session_digest,body_hash,expires_at)
            values ($1,$2,$3,now()+interval '90 seconds')
            """, Secure.Hash(ticket), _actor.Digest, Fingerprint(review)).Run(Ct);
        return Ok(new { ticket, review.Summary, review.Before, review.After, validSeconds = 90 }, "请核对变更");
    }

    private async Task<IResult> Confirm()
    {
        await store.ChangeLock.WaitAsync(Ct);
        try
        {
            var actor = await store.Session(_actor.Digest, false, Ct);
            if (actor == null || !actor.Can(_r.Action)) return await Reject("会话或权限已经变更。", 403);
            string? expected = await store.Data.Sql("""
                delete from tide_ops.confirmation where digest=$1 and session_digest=$2 and expires_at>now()
                returning body_hash
                """, Secure.Hash(_r.Ticket), _actor.Digest).Scalar<string>(Ct);
            if (expected == null) return await Reject("确认已过期或已使用，请重新预览。");
            var review = await ReviewChange();
            if (review.Error != null) return await Reject(review.Error);
            if (!Secure.Equal(expected, Fingerprint(review)))
                return await Reject("对象状态或请求内容有变化，请重新预览。");

            // Reserve an immutable audit identity before a cross-service mutation. If the process
            // stops between command and result, pending stays visible instead of claiming success.
            await store.Log(_id, actor.Name, _r.Action, _r.Target, _r.Reason, "pending", "等待服务确认");
            _pending = true;
            AdminOutcome outcome;
            object? data = null;
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            if (_r.Action is "platform.publish" or "platform.rollback")
                return await PublishGame(review, deadline.Token);
            if (_r.Action.StartsWith("policy.", StringComparison.Ordinal))
                outcome = await Publish(review, deadline.Token);
            else if (_r.Action.StartsWith("access.", StringComparison.Ordinal))
                (outcome, data) = await Access(review, deadline.Token);
            else
                outcome = await ops.ExecuteAsync(new AdminCommand(_r.Action, _r.Target, _r.Reason, _id, _r.Value, _r.Text, _r.Reference), deadline.Token);
            await store.Finish(_id, outcome.Success ? "success" : "rejected", outcome.Message,
                outcome.Before ?? review.Before, outcome.After ?? (outcome.Success ? review.After : review.Before));
            _pending = false;
            return outcome.Success ? Ok(data, outcome.Message) : Fail(409, outcome.Message);
        }
        finally { store.ChangeLock.Release(); }
    }

    private async Task<Review> ReviewChange()
    {
        if (_r.Reason.Trim().Length < 3 || _r.Reason.Any(char.IsControl)) return Invalid("请填写至少 3 个字符的具体理由。");
        if (string.IsNullOrWhiteSpace(_r.Target) || _r.Target.Any(char.IsControl)) return Invalid("操作对象不能为空。");
        switch (_r.Action)
        {
            case "policy.publish":
            case "policy.rollback":
                return await ReviewPolicy();
            case "platform.publish":
            case "platform.rollback":
                return await ReviewGame();
            case "access.invite":
            case "access.revokeInvite":
            case "access.revoke":
            case "access.role":
            case "access.disable":
            case "access.enable":
                return await ReviewAccess();
            case AdminActions.Drain:
            case AdminActions.Resume:
            case AdminActions.Capacity:
                var n = (await ops.SnapshotAsync(Ct)).Nodes.FirstOrDefault(x => x.Id == _r.Target);
                if (n == null) return Invalid("节点不存在。");
                var before = new { n.Id, n.Capacity, n.Draining };
                if (_r.Action == AdminActions.Capacity)
                {
                    int max = n.MaxCapacity > 0 ? n.MaxCapacity : 4096;
                    if (_r.Value < 1 || _r.Value > max) return Invalid($"该节点接局上限应为 1 至 {max}。");
                    if (_r.Value == n.Capacity) return Invalid("接局上限没有变化。");
                    return new("调整接局上限，已有对局继续运行。", before, new { n.Id, capacity = _r.Value, n.Draining });
                }
                bool drain = _r.Action == AdminActions.Drain;
                if (n.Draining == drain) return Invalid(drain ? "该节点已处于停接状态。" : "该节点当前未停接。");
                return new(drain ? "停止分配新局，已有对局与重连不受影响。" : "允许通过健康与负载检查后接收新局。",
                    before, new { n.Id, n.Capacity, draining = drain });
            case AdminActions.Dissolve:
            case AdminActions.Abort:
                var room = (await ops.SnapshotAsync(Ct)).Rooms.FirstOrDefault(x => x.Id == _r.Target);
                if (room == null) return Invalid("当前房间不存在。");
                bool abort = _r.Action == AdminActions.Abort;
                if (abort ? !room.CanAbort || room.MatchId.Length == 0 || room.MatchId != _r.Reference :
                    room.State is not ("waiting" or "queued"))
                    return Invalid(abort ? "仅可终止已判定异常的当前对局。" : "该房间已离开等待或排队阶段。");
                return new(abort ? "作废异常对局并通知玩家，不改写竞技结果。" : "解散房间并通知房内玩家。",
                    new { room.Id, room.MatchId, room.State, players = room.Seats.Select(s => s.PlayerId).ToArray() },
                    new { state = abort ? "void" : "closed" });
            case AdminActions.Kick:
            case AdminActions.Ban:
            case AdminActions.Unban:
            case AdminActions.Notify:
            case AdminActions.Reply:
                var detail = await ops.PlayerAsync(_r.Target, Ct);
                if (detail == null) return Invalid("玩家不存在。");
                var player = detail.Player;
                var original = new { player.Id, player.Name, player.BannedUntil };
                switch (_r.Action)
                {
                    case AdminActions.Kick:
                        return new("撤销玩家当前会话，允许重新登录。", original, new { session = "revoked" });
                    case AdminActions.Ban:
                        if (_r.Value is < 1 or > 525600) return Invalid("封禁时长应为 1 分钟至 365 天。");
                        return new("限时封禁并撤销当前会话。", original, new { minutes = _r.Value });
                    case AdminActions.Unban:
                        if (!(player.BannedUntil > DateTimeOffset.UtcNow)) return Invalid("当前没有有效封禁。");
                        return new("立即解除封禁。", original, new { banned = false });
                    default:
                        if (_r.Text.Trim().Length < 1 || _r.Text.Length > 400) return Invalid("请输入 1–400 字的内容。");
                        if (_r.Action == AdminActions.Reply &&
                            !detail.Appeals.Any(x => x.Id == _r.Reference && string.IsNullOrEmpty(x.Reply)))
                            return Invalid("找不到待处理申诉或申诉已回复。");
                        return new(_r.Action == AdminActions.Reply ? "结单并发送申诉答复。" : "发送系统通知给该玩家。",
                            original, new { _r.Text, _r.Reference });
                }
            default: return Invalid("找不到该管理操作。");
        }
    }

    private async Task<Review> ReviewPolicy()
    {
        var current = store.Policies.Current;
        if (_r.Target != "policy" || _r.Value != current.Revision)
            return Invalid("运营配置已更新，请刷新后再编辑。");
        TidePolicy? next = _r.Policy;
        bool rollback = _r.Action == "policy.rollback";
        if (rollback)
        {
            if (!int.TryParse(_r.Reference, out int revision) || revision < 1 || revision >= current.Revision)
                return Invalid("回滚版本号无效。");
            string? prior = await store.Data.Sql("select data from tide_ops.policy where revision=$1", revision).Scalar<string>(Ct);
            if (prior == null) return Invalid("找不到所选历史版本。");
            next = Secure.Parse<TidePolicy>(prior);
        }
        if (next?.Announcement == null || next.MinimumVersion == null || next.Maps == null)
            return Invalid("配置字段不完整。");
        if (!rollback && next.Revision != current.Revision) return Invalid("请刷新后再编辑配置。");
        if (next.Announcement.Length > 500) return Invalid("公告不得超过 500 个字符。");
        if (!Secure.Version().IsMatch(next.MinimumVersion) || !Version.TryParse(next.MinimumVersion, out _))
            return Invalid("最低版本应为三段数字，例如 1.0.0。");
        if (next.MaxSeats is < 2 or > 8 || next.StartingCredits is < 300 or > 10000 || next.MaxAiDifficulty is < 0 or > 3)
            return Invalid("席位应为 2–8，初始资源应为 300–10000，AI 上限应为 0–3。");
        int mapCount = store.Policies.MapNames.Length;
        if (next.Maps.Length < 1 || next.Maps.Length > mapCount || next.Maps.Any(x => x < 0 || x >= mapCount) ||
            next.Maps.Distinct().Count() != next.Maps.Length)
            return Invalid("请至少选择一张有效地图，不能重复。");
        if (next.MaintenanceFrom.HasValue != next.MaintenanceUntil.HasValue ||
            next.MaintenanceFrom >= next.MaintenanceUntil ||
            next.MaintenanceUntil - next.MaintenanceFrom > TimeSpan.FromDays(30))
            return Invalid("维护的开始和结束时间须成对填写，时长不能超过 30 天。");
        if (!rollback && next.MaintenanceUntil <= DateTimeOffset.UtcNow &&
            (current.MaintenanceFrom != next.MaintenanceFrom || current.MaintenanceUntil != next.MaintenanceUntil))
            return Invalid("新维护窗口的结束时间必须晚于当前时间。");
        next = next with
        {
            Announcement = next.Announcement.Trim(), Maps = next.Maps.Order().ToArray(),
            MaintenanceFrom = next.MaintenanceFrom?.ToUniversalTime(), MaintenanceUntil = next.MaintenanceUntil?.ToUniversalTime(),
            Revision = current.Revision
        };
        if (Secure.Format(current) == Secure.Format(next)) return Invalid("运营配置没有变化。");
        return new(rollback ? $"将版本 {_r.Reference} 恢复为新的配置版本。" : "发布运营配置，已开局的规则保持不变。",
            current, next with { Revision = current.Revision + 1 });
    }

    private async Task<AdminOutcome> Publish(Review review, CancellationToken ct)
    {
        var next = (TidePolicy)review.After!;
        int changed = await store.Data.Sql("""
            insert into tide_ops.policy(revision,data,actor,reason)
            values($1,$2::jsonb,$3,$4) on conflict do nothing
            """, next.Revision, Secure.Format(next), _actor.Name, _r.Reason).Run(ct);
        if (changed != 1) return new(false, "版本冲突，请刷新后核对。");
        store.Policies.Replace(next);
        return new(true, $"运营配置 v{next.Revision} 已生效");
    }

    private async Task<Review> ReviewAccess()
    {
        string target = _r.Target;
        if (!Secure.Name().IsMatch(target)) return Invalid("管理员用户名需为 3–32 位小写字母、数字、点、短横线或下划线，以字母开头。");
        if (_r.Action is "access.invite" or "access.role" && !RoleName(_r.Text)) return Invalid("角色无效。");
        if (target == _actor.Name) return Invalid("请使用其他超级管理员调整本账号，退出请用个人菜单。");
        var item = (await store.Data.Sql("select role,active from tide_ops.account where name=$1", target)
            .Read(r => new { role = r.GetString(0), active = r.GetBoolean(1) }, Ct)).SingleOrDefault();
        if (_r.Action == "access.invite")
        {
            if (item != null) return Invalid("管理员已存在。");
            return new("生成 15 分钟有效的单次邀请，并撤销同名旧邀请。", null, new { name = target, role = _r.Text });
        }
        if (_r.Action == "access.revokeInvite")
            return new("撤销尚未使用的邀请。", new { name = target }, null);
        if (item == null) return Invalid("找不到该管理员。");
        return _r.Action switch
        {
            "access.role" when item.role != _r.Text => new("更改角色并撤销会话。", item, new { role = _r.Text, item.active }),
            "access.disable" when item.active => new("停用账号并撤销会话。", item, new { item.role, active = false }),
            "access.enable" when !item.active => new("恢复账号，需重新认证。", item, new { item.role, active = true }),
            "access.revoke" => new("立即撤销所有已登录会话。", item, new { session = "revoked" }),
            _ => Invalid("该状态无需变更。")
        };
    }

    private async Task<(AdminOutcome, object?)> Access(Review _, CancellationToken ct)
    {
        var target = _r.Target;
        if (_r.Action == "access.invite")
        {
            var invite = Secure.Token();
            var until = DateTimeOffset.UtcNow.AddMinutes(15);
            await store.Data.Sql("""
                insert into tide_ops.invite(name,role,issued_by,digest,expires_at) values($1,$2,$3,$4,$5)
                on conflict(name) do update set digest=excluded.digest,role=excluded.role,issued_by=excluded.issued_by,
                issued_at=now(),expires_at=excluded.expires_at
                """, target, _r.Text, _actor.Name, Secure.Hash(invite), until).Run(ct);
            return (new(true, "邀请已生成，仅显示一次"), new { invite, until });
        }
        if (_r.Action == "access.revokeInvite")
        {
            int count = await store.Data.Sql("delete from tide_ops.invite where name=$1", target).Run(ct);
            return (new(count > 0, count > 0 ? "邀请已撤销" : "邀请已失效"), null);
        }
        await using var conn = await store.Data.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        if (_r.Action == "access.role")
            await conn.Sql("update tide_ops.account set role=$2 where name=$1", target, _r.Text).Run(ct);
        if (_r.Action is "access.disable" or "access.enable")
            await conn.Sql("update tide_ops.account set active=$2 where name=$1", target, _r.Action == "access.enable").Run(ct);
        await conn.Sql("delete from tide_ops.session where name=$1", target).Run(ct);
        await tx.CommitAsync(ct);
        return (new(true, "管理员权限已更新，会话已撤销"), null);
    }
}
