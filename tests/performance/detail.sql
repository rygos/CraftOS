\set order_id random(1, :orders)
\set company_id 1 + (:order_id - 1) % :companies
SELECT w.id, w.quantity * p.net_cents AS total_cents
FROM work_order w JOIN product p ON p.id = w.product_id
WHERE w.id = :order_id AND w.company_id = :company_id;
