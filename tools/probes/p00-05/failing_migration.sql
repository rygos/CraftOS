-- Only run in the disposable reference cluster, wrapped in a single transaction.
SET LOCAL ROLE craftos_probe_owner;
CREATE TABLE craftos_probe_org.must_roll_back (id integer PRIMARY KEY);
DO $probe$ BEGIN
  RAISE EXCEPTION USING ERRCODE = 'C0005', MESSAGE = 'P0005 expected DDL rollback';
END $probe$;
