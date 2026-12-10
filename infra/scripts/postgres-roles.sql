-- Postgres post-step: one Entra-backed login per service, with rights on its own database only.
-- Run once per service, as the Entra administrator, connected to the `postgres` database.
-- See infra/README.md "Postgres post-step" for how to reach the private endpoint.
--
-- Replace :svc with the service name (for example care-record). The identity name is the
-- user-assigned managed identity Terraform created: id-<service>-careloop-<env>-<region>.
--
--   \set svc care-record
--   \set ident id-care-record-careloop-dev-eus2
--
-- No password exists anywhere: the service signs in with its workload identity token.

SELECT * FROM pgaadauth_create_principal(:'ident', false, false);

-- Nobody else can open this service's database.
REVOKE ALL ON DATABASE :"svc" FROM PUBLIC;
GRANT CONNECT, TEMPORARY ON DATABASE :"svc" TO :"ident";

\connect :"svc"

-- The service owns its own database (as the migrator does in Compose), so EF Core migrations and Wolverine's
-- own schema can be created by the same login. It has no rights on any other database on the server.
-- Row-level security and finer roles are added by the service migrations.
ALTER DATABASE :"svc" OWNER TO :"ident";
ALTER SCHEMA public OWNER TO :"ident";
REVOKE ALL ON SCHEMA public FROM PUBLIC;
CREATE SCHEMA IF NOT EXISTS wolverine AUTHORIZATION :"ident";
