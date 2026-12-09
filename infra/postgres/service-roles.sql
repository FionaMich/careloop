-- Least-privilege logins for one service database. Run as a superuser while connected to that database:
--   psql -d care_record -v service=care_record -v app_password=... -v migrator_password=... -f service-roles.sql
-- <service>_migrator owns the database and runs migrations (DDL). <service>_app_rw is what the running service
-- uses: data changes only, no DDL, no RLS bypass. Roles are cluster-wide, so each service gets its own pair
-- rather than one shared app_rw that could read another service's tables. Safe to run more than once.
\set ON_ERROR_STOP on
\set migrator_role :service '_migrator'
\set app_role :service '_app_rw'
SELECT current_database() AS db \gset

SELECT format('CREATE ROLE %I LOGIN PASSWORD %L', :'migrator_role', :'migrator_password')
WHERE NOT EXISTS (SELECT FROM pg_roles WHERE rolname = :'migrator_role') \gexec
SELECT format('CREATE ROLE %I LOGIN NOBYPASSRLS PASSWORD %L', :'app_role', :'app_password')
WHERE NOT EXISTS (SELECT FROM pg_roles WHERE rolname = :'app_role') \gexec

ALTER DATABASE :"db" OWNER TO :"migrator_role";
REVOKE ALL ON DATABASE :"db" FROM PUBLIC;
GRANT CONNECT ON DATABASE :"db" TO :"app_role";
ALTER SCHEMA public OWNER TO :"migrator_role";
GRANT USAGE ON SCHEMA public TO :"app_role";
ALTER DEFAULT PRIVILEGES FOR ROLE :"migrator_role" IN SCHEMA public
    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO :"app_role";
ALTER DEFAULT PRIVILEGES FOR ROLE :"migrator_role" IN SCHEMA public
    GRANT USAGE, SELECT ON SEQUENCES TO :"app_role";

-- Wolverine creates and upgrades its outbox, inbox and node tables at startup as the app login, inside this schema only.
CREATE SCHEMA IF NOT EXISTS wolverine AUTHORIZATION :"app_role";
