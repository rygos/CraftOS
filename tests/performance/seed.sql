-- Only for the disposable P00-17 cluster. Dense integer keys are local load coordinates.
CREATE TABLE product (
    id integer PRIMARY KEY,
    sku text NOT NULL UNIQUE,
    net_cents integer NOT NULL CHECK (net_cents > 0)
);
CREATE TABLE work_order (
    id integer PRIMARY KEY,
    company_id integer NOT NULL,
    product_id integer NOT NULL REFERENCES product,
    quantity integer NOT NULL CHECK (quantity > 0)
);
INSERT INTO product
SELECT i, 'SHK-' || lpad(i::text, 8, '0'), 100 + (i * 13) % 50000
FROM generate_series(1, :products) i;
INSERT INTO work_order
SELECT i, 1 + (i - 1) % :companies, 1 + (i * 37) % :products, 1 + (i % 9)
FROM generate_series(1, :orders) i;
ANALYZE product;
ANALYZE work_order;
CREATE TEMP TABLE verified (ok boolean NOT NULL CHECK (ok));
INSERT INTO verified SELECT count(*) = :products FROM product;
INSERT INTO verified SELECT count(*) = :orders AND count(DISTINCT company_id) = :companies FROM work_order;
EXPLAIN (ANALYZE, BUFFERS) SELECT w.quantity * p.net_cents FROM work_order w
JOIN product p ON p.id = w.product_id WHERE w.id = 1 AND w.company_id = 1;
EXPLAIN (ANALYZE, BUFFERS) SELECT sku, net_cents FROM product
WHERE sku >= 'SHK-00000100' ORDER BY sku LIMIT 20;
