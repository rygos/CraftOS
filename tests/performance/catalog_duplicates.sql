-- Only for an isolated, disposable CraftOS test database after Catalog migrations.
-- Run with psql -X -v ON_ERROR_STOP=1 as the test database administrator.
BEGIN;
SET LOCAL statement_timeout='360s';
SET LOCAL craftos.tenant_id = '603eab23-b634-4b54-a618-f93c9656c80d';
SET LOCAL craftos.actor_id = '40f51bfc-e119-4513-b9e0-c00cf83d1ce5';
SET LOCAL craftos.membership_id = 'b611e419-904a-4484-b9c3-481e7f692854';
SET LOCAL craftos.operation = 'catalog.edit';
SET LOCAL craftos.directory_action = 'import';
INSERT INTO catalog.manufacturer(tenant_id,id,number,name)
VALUES ('603eab23-b634-4b54-a618-f93c9656c80d','2dbde675-5f92-4dcf-a472-1f12af394d3c','M','Synthetische Messung'),
       ('603eab23-b634-4b54-a618-f93c9656c80d','399faf03-11aa-40e2-b1da-61a1be90a203','N','Zweiter Hersteller');
INSERT INTO catalog.article_group(tenant_id,id,number,name)
VALUES ('603eab23-b634-4b54-a618-f93c9656c80d','a501cb9d-9f62-4ad0-9ac7-770be44f4f82','GR','Synthetik');
INSERT INTO catalog.product(tenant_id,id,number,name,manufacturer_id,maker_number,group_id,revision)
SELECT '603eab23-b634-4b54-a618-f93c9656c80d',gen_random_uuid(),'A-'||n,'Katalogteil '||n,
'2dbde675-5f92-4dcf-a472-1f12af394d3c','M-'||n,'a501cb9d-9f62-4ad0-9ac7-770be44f4f82',1 FROM generate_series(1,1000000) n;

INSERT INTO catalog.product(tenant_id,id,number,name,manufacturer_id,maker_number,group_id,revision)
SELECT '603eab23-b634-4b54-a618-f93c9656c80d',gen_random_uuid(),'B-'||n,'Katalogteil '||n,
'399faf03-11aa-40e2-b1da-61a1be90a203','M-'||n,'a501cb9d-9f62-4ad0-9ac7-770be44f4f82',1 FROM generate_series(1,1000000) n;
ANALYZE catalog.product;
SET LOCAL ROLE craftos_host_runtime;
SET LOCAL craftos.directory_action = 'configure';
DO $series$
BEGIN
    IF catalog.directory_maximum('603eab23-b634-4b54-a618-f93c9656c80d','product','A-{NR}',1) <> 1000000
    THEN RAISE EXCEPTION 'Unexpected historical maximum'; END IF;
END
$series$;
INSERT INTO catalog.directory_series_edition
    (tenant_id,kind,revision,mode,pattern,digits,previous_next,start_floor,actor_id,membership_id,reason)
VALUES ('603eab23-b634-4b54-a618-f93c9656c80d','product',1,'automatic','A-{NR}',1,1,1000001,
        '40f51bfc-e119-4513-b9e0-c00cf83d1ce5','b611e419-904a-4484-b9c3-481e7f692854','Synthetische Messung');
SET LOCAL craftos.operation = 'catalog.read';
SET LOCAL craftos.directory_action = 'read';
DO $test$
BEGIN
    IF (SELECT count(*) FROM catalog.product WHERE tenant_id='603eab23-b634-4b54-a618-f93c9656c80d') <> 2000000
       OR (SELECT number FROM catalog.product WHERE tenant_id='603eab23-b634-4b54-a618-f93c9656c80d'
           AND manufacturer_id='2dbde675-5f92-4dcf-a472-1f12af394d3c' AND maker_number='M-998000') IS DISTINCT FROM 'A-998000'
       OR (SELECT number FROM catalog.product WHERE tenant_id='603eab23-b634-4b54-a618-f93c9656c80d'
           AND manufacturer_id='399faf03-11aa-40e2-b1da-61a1be90a203' AND maker_number='M-998000') IS DISTINCT FROM 'B-998000'
       OR EXISTS (SELECT 1 FROM catalog.product WHERE tenant_id='603eab23-b634-4b54-a618-f93c9656c80d'
           AND manufacturer_id='2dbde675-5f92-4dcf-a472-1f12af394d3c' AND maker_number='M-9980000') THEN
        RAISE EXCEPTION 'Duplicate fixture did not produce expected keys';
    END IF;
END
$test$;
EXPLAIN (ANALYZE, BUFFERS) SELECT * FROM catalog.product
    WHERE tenant_id='603eab23-b634-4b54-a618-f93c9656c80d' AND number='A-998000';
EXPLAIN (ANALYZE, BUFFERS) SELECT * FROM catalog.product
    WHERE tenant_id='603eab23-b634-4b54-a618-f93c9656c80d'
      AND manufacturer_id='2dbde675-5f92-4dcf-a472-1f12af394d3c' AND maker_number='M-998000';
EXPLAIN (ANALYZE, BUFFERS) SELECT * FROM catalog.product
    WHERE tenant_id='603eab23-b634-4b54-a618-f93c9656c80d'
      AND manufacturer_id='399faf03-11aa-40e2-b1da-61a1be90a203' AND maker_number='M-998000';
EXPLAIN (ANALYZE, BUFFERS) SELECT * FROM catalog.product
    WHERE tenant_id='603eab23-b634-4b54-a618-f93c9656c80d'
      AND manufacturer_id='2dbde675-5f92-4dcf-a472-1f12af394d3c' AND maker_number='M-9980000';
-- Exercise the same composite lookup as a full 200-line import.
EXPLAIN (ANALYZE, BUFFERS) SELECT p.* FROM catalog.product p
    JOIN unnest(array_fill('2dbde675-5f92-4dcf-a472-1f12af394d3c'::uuid,ARRAY[200]),
                ARRAY(SELECT 'M-' || n FROM generate_series(998000,998199) n)) AS requested(maker,code)
      ON p.manufacturer_id=requested.maker AND p.maker_number=requested.code
    WHERE p.tenant_id='603eab23-b634-4b54-a618-f93c9656c80d';
SET LOCAL craftos.operation='catalog.edit';
SET LOCAL craftos.directory_action='direct';
SET LOCAL craftos.directory_request='fbfd32f5-dd35-41c5-8415-ff93c32044d7';
SELECT set_config('craftos.directory_digest',repeat('A',64),true);
INSERT INTO catalog.product(tenant_id,id,number,name,manufacturer_id,maker_number,group_id,revision)
VALUES ('603eab23-b634-4b54-a618-f93c9656c80d',gen_random_uuid(),'A-1000001','Nach Konfiguration',
        '2dbde675-5f92-4dcf-a472-1f12af394d3c','M-1000001','a501cb9d-9f62-4ad0-9ac7-770be44f4f82',1);
DO $check$
BEGIN
    IF (SELECT next FROM catalog.directory_series_floor WHERE kind='product'
        AND tenant_id='603eab23-b634-4b54-a618-f93c9656c80d') IS DISTINCT FROM 1000002
    THEN RAISE EXCEPTION 'Invalid continuation after automatic assignment'; END IF;
END
$check$;
ROLLBACK;
SELECT count(*) AS after_rollback FROM catalog.product WHERE tenant_id='603eab23-b634-4b54-a618-f93c9656c80d';
