\set start_id random(1, :products - 19)
SELECT sku, net_cents FROM product
WHERE sku >= 'SHK-' || lpad(:start_id::text, 8, '0')
ORDER BY sku LIMIT 20;
