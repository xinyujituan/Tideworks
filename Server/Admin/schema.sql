-- 同一数据库内独立 schema。仅追加配置版本与已完成审计，禁止后台接口篡改战绩。
create schema if not exists tide_ops;
create table if not exists tide_ops.account (
    name text primary key,
    role text not null check(role in ('reader','support','operator','engineer','root')),
    password_hash text not null,
    otp bytea not null,
    last_counter bigint not null,
    active boolean not null default true,
    created_at timestamptz not null default now(),
    last_login timestamptz
);
create table if not exists tide_ops.session (
    digest text primary key,
    name text not null references tide_ops.account(name),
    created_at timestamptz not null default now(),
    seen_at timestamptz not null default now(),
    expires_at timestamptz not null
);
create index if not exists ops_session_name on tide_ops.session(name);
create table if not exists tide_ops.invite (
    digest text primary key,
    name text not null unique,
    role text not null check(role in ('reader','support','operator','engineer','root')),
    issued_by text not null,
    issued_at timestamptz not null default now(),
    expires_at timestamptz not null
);
create table if not exists tide_ops.confirmation (
    digest text primary key,
    session_digest text not null references tide_ops.session(digest) on delete cascade,
    body_hash text not null,
    expires_at timestamptz not null
);
create table if not exists tide_ops.throttle (
    bucket text primary key,
    attempts integer not null,
    reset_at timestamptz not null
);
create table if not exists tide_ops.policy (
    revision integer primary key,
    data jsonb not null,
    actor text not null,
    reason text not null,
    at timestamptz not null default now()
);
create table if not exists tide_ops.audit (
    id bigint generated always as identity primary key,
    at timestamptz not null default now(),
    request_id text not null unique,
    actor text not null,
    action text not null,
    target text not null,
    reason text not null,
    outcome text not null check(outcome in ('pending','success','denied','rejected','error')),
    message text not null,
    prior jsonb,
    changed jsonb
);
create index if not exists ops_audit_time on tide_ops.audit(at desc);
create index if not exists ops_audit_actor on tide_ops.audit(actor,at desc);
create index if not exists ops_audit_action on tide_ops.audit(action,at desc);
create index if not exists ops_audit_target on tide_ops.audit(target,at desc);
create or replace function tide_ops.guard_history() returns trigger language plpgsql as $$
begin
    if tg_table_name='audit' and tg_op='UPDATE' then
        if old.outcome='pending' and new.outcome<>'pending'
           and (old.id,old.at,old.request_id,old.actor,old.action,old.target,old.reason)
             = (new.id,new.at,new.request_id,new.actor,new.action,new.target,new.reason) then
            return new;
        end if;
    end if;
    raise exception 'append-only admin history';
end $$;
create or replace trigger audit_is_append_only before update or delete on tide_ops.audit
for each row execute function tide_ops.guard_history();
create or replace trigger policy_is_append_only before update or delete on tide_ops.policy
for each row execute function tide_ops.guard_history();

-- 采样与统计来自大厅真实状态，空窗不填零。
create table if not exists tide_ops.sample (
    at timestamptz primary key default now(),
    online integer not null,
    running integer not null,
    queued integer not null,
    average_cpu double precision not null,
    worst_step double precision not null,
    alerts integer not null,
    oldest_queue double precision not null
);
create table if not exists tide_ops.node_sample (
    id text not null,
    at timestamptz not null default now(),
    running integer not null,
    cpu double precision not null,
    memory double precision not null,
    step double precision not null,
    timeout_pct double precision not null,
    network double precision not null,
    healthy boolean not null,
    primary key(id,at)
);
create index if not exists ops_node_sample_at on tide_ops.node_sample(at);
-- Older samples stay nullable. Missing measurements must not become zeroes.
alter table tide_ops.node_sample
    add column if not exists step_p99 double precision,
    add column if not exists wait_p99 double precision,
    add column if not exists unit_used integer,
    add column if not exists unit_budget integer,
    add column if not exists entities integer;
