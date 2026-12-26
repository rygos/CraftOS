"""Synthetic fixtures and operator observations. No SQL is supplied to the worker."""
import contextlib
import os
import selectors
import subprocess
from uuid import UUID

from prepare import require
from recovery.source import sql
from recovery.vault import read_file


def uid(kind, n=1):
    return f'{kind:x}0000000-0000-0000-0000-{n:012d}'


ANCHOR = uid(1)
TENANTS = [ANCHOR, uid(1, 2)]
ATTACHMENT = f'documents/{ANCHOR}/{uid(5)}/{uid(3)}/example.bin'
PAYLOAD = b'CraftOS synthetic recovery\x00\xff'


def seed(db, active):
    require(sql(db, 'SHOW server_version_num;') == '180007')
    require(sql(db, 'SELECT NOT EXISTS(SELECT FROM tenancy.tenant) AND NOT EXISTS(SELECT FROM portal.case_grant);') == 't')
    grants = ''
    if active:
        for n in range(1, 10):
            grants += f"""
            INSERT INTO portal.case_grant
                (tenant_id,id,company_id,customer_id,order_id,user_id,label,actor_id,occurred_at)
            VALUES ('{ANCHOR}','{uid(2,n)}','{uid(5)}','{uid(4)}','{uid(6,n)}','{uid(7)}',
                    'synthetic','{uid(8)}',clock_timestamp() - interval '2 days');
            """
    sql(db, f"""
        BEGIN;
        INSERT INTO tenancy.tenant (id,name,revision,creator_id,request_id)
        VALUES ('{ANCHOR}','Synthetic A',1,'{uid(15)}','{uid(3,11)}'),
               ('{TENANTS[1]}','Synthetic B',1,'{uid(15,2)}','{uid(3,12)}');
        INSERT INTO tenancy.company (tenant_id,id,name) VALUES ('{ANCHOR}','{uid(5)}','Synthetic');
        INSERT INTO tenancy.letterhead (tenant_id,company_id,id,lines)
        VALUES ('{ANCHOR}','{uid(5)}','{uid(3,2)}','Synthetic');
        INSERT INTO tenancy.number_series (tenant_id,company_id,id,prefix,next_number,letterhead_id,profile)
        VALUES ('{ANCHOR}','{uid(5)}','{uid(3,3)}','S',2,'{uid(3,2)}','synthetic');
        INSERT INTO tenancy.company_document (tenant_id,company_id,id,series_id,request_id,sequence_number,
            document_date,title,net_amount,tax_amount,gross_amount,currency,snapshot)
        VALUES ('{ANCHOR}','{uid(5)}','{uid(3)}','{uid(3,3)}','{uid(3,4)}',1,
                '2026-12-01','Synthetic',1,0,1,'EUR','{{}}');
        {grants}
        COMMIT;
    """)


def known_open(db, number):
    # Only private replacement IDs for the two deliberately controlled
    # transitions. Neither ID suffices to redeem a link. Never read a digest.
    require(number in (8, 9))
    result = sql(db, f"""
        SELECT i.invitation_id FROM portal.feedback_invitation i
        JOIN portal.feedback_release_gate g USING (tenant_id,grant_id,company_id,customer_id,order_id)
        WHERE g.active AND i.tenant_id='{ANCHOR}' AND i.grant_id='{uid(2,number)}'
          AND i.company_id='{uid(5)}' AND i.customer_id='{uid(4)}' AND i.order_id='{uid(6,number)}'
          AND i.revision=1 AND i.expires_at>clock_timestamp()
          AND NOT EXISTS (SELECT FROM portal.feedback_terminal_claim c
                          WHERE (c.tenant_id,c.grant_id)=(i.tenant_id,i.grant_id))
          AND NOT EXISTS (SELECT FROM portal.case_rating r
                          WHERE (r.tenant_id,r.grant_id)=(i.tenant_id,i.grant_id));
    """)
    require(UUID(result).int and str(UUID(result)) == result)
    return result


def matrix(db, later, replaced=False):
    # Exact decision, score, provenance and grant for every revision, on
    # top of the operator's pinned catalog, scope, time and fingerprint proof.
    expected = []
    for n in range(1, 10):
        for revision in range(1, 3 if n == 9 or n == 8 and replaced else 2):
            status = {5: 'stars', 6: 'skip', 7: 'revoked'}.get(n, 'open')
            if later:
                status = {1: 'stars', 2: 'skip', 3: 'revoked'}.get(n, status)
            if n == 9 or n == 8 and replaced:
                status = 'superseded' if revision == 1 else ('stars' if n == 8 else 'open')
            stars = {1: 1, 5: 5, 8: 3}[n] if status == 'stars' else None
            account = later and n == 6
            origin = 'account-session' if account else 'feedback-link' if stars else 'none'
            score = 2 if account else stars or 0
            active = not (later and n == 4)
            withdrawn = status == 'revoked' or later and n == 5
            issue = n if revision == 1 else 100 + n
            expected.append(f"('{uid(2,n)}'::uuid,'{uid(6,n)}'::uuid,{revision},'{uid(11,issue)}'::uuid,"
                            f"'{status}',{active},{withdrawn},{stars or 0},'{origin}',{score})")
    require(sql(db, f"""
        WITH expected AS (VALUES {','.join(expected)}), actual AS (
            SELECT i.grant_id,i.order_id,i.revision,i.issue_request_id,coalesce(c.kind,'open'),g.active,
                   v.invitation_id IS NOT NULL,coalesce(r.score,0),coalesce(a.feedback_origin,'none'),coalesce(a.score,0)
            FROM portal.feedback_invitation i
            JOIN portal.feedback_release_gate g USING (tenant_id,grant_id,company_id,customer_id,order_id)
            LEFT JOIN portal.feedback_terminal_claim c USING (tenant_id,grant_id,invitation_id)
            LEFT JOIN portal.feedback_revocation v USING (tenant_id,grant_id,invitation_id)
            LEFT JOIN portal.feedback_receipt r USING (tenant_id,grant_id,invitation_id)
            LEFT JOIN portal.case_rating a ON (a.tenant_id,a.grant_id)=(i.tenant_id,i.grant_id)
                                          AND c.kind IS DISTINCT FROM 'superseded'
            WHERE i.tenant_id='{ANCHOR}' AND i.company_id='{uid(5)}' AND i.customer_id='{uid(4)}'
              AND i.issued_by='{uid(8)}' AND i.issuer_membership_id='{uid(9)}'
        )
        SELECT NOT EXISTS ((TABLE expected EXCEPT ALL TABLE actual) UNION ALL
                           (TABLE actual EXCEPT ALL TABLE expected))
           AND (SELECT count(*) FROM portal.case_grant)=9
           AND (SELECT count(*) FROM portal.feedback_invitation)={len(expected)}
           AND (SELECT count(*) FROM portal.case_rating)={(3 if later else 1) + int(replaced)}
           AND NOT EXISTS(SELECT FROM portal.order_confirmation)
           AND NOT EXISTS(SELECT FROM communication.customer_message)
           AND NOT EXISTS(SELECT FROM tenancy.outbox);
    """) == 't')


@contextlib.contextmanager
def process(worker, root, action, previous=None):
    require(action in ('first', 'writer', 'verify', 'replace-known-open'))
    require((previous is not None) == (action in ('writer', 'replace-known-open')))
    read_file(root / '.craftos-dev/host-runtime.conn', private=True, limit=512)
    env = {k: os.environ[k] for k in ('PATH', 'HOME', 'DOTNET_ROOT', 'DOTNET_CLI_HOME') if k in os.environ}
    with subprocess.Popen(['dotnet', worker / 'CraftOS.PostgreSql.Tests.dll'], cwd=root, env=env,
                          stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, bufsize=0) as child:
        def send(line):
            child.stdin.write((line + '\n').encode('ascii'))

        def expect(line):
            with selectors.DefaultSelector() as selector:
                selector.register(child.stdout, selectors.EVENT_READ)
                require(selector.select(30))
                require(child.stdout.readline(32) == (line + '\n').encode('ascii'))

        try:
            send(action)
            if previous is not None:
                send(previous)
            yield send, expect
            expect('done')
            require(child.wait(timeout=15) == 0 and child.stdout.read(1) == b'')
        finally:
            if child.poll() is None:
                child.kill()
                child.wait(timeout=15)


def once(worker, root, action, previous=None):
    with process(worker, root, action, previous):
        pass
