-- REVIEW ONLY. NOT REGISTERED AS AN EF MIGRATION AND NEVER AUTO-APPLIED.
-- Candidate schema migration 23. No roles/grants or operational adapter enabled.
-- Legal retention, scoped processing identity and RLS policies require approval.
BEGIN;
CREATE SCHEMA privacy;
REVOKE ALL ON SCHEMA privacy FROM PUBLIC;
CREATE TABLE privacy.account_deletion_jobs (
  request_id uuid PRIMARY KEY,
  environment_id varchar(128) NOT NULL,
  revision bigint NOT NULL DEFAULT 0 CHECK (revision >= 0),
  snapshot jsonb NOT NULL,
  lease_id uuid,
  lease_until timestamptz,
  fence bigint NOT NULL DEFAULT 0 CHECK (fence >= 0),
  CHECK ((lease_id IS NULL) = (lease_until IS NULL)),
  CHECK (snapshot->>'RequestId' = request_id::text),
  CHECK (snapshot->>'EnvironmentId' = environment_id),
  CHECK ((snapshot->>'Revision')::bigint = revision),
  CHECK (snapshot ? 'Phase' AND snapshot ? 'Status' AND snapshot ? 'SubjectFingerprint')
);
CREATE TABLE privacy.restore_exclusions (
  environment_id varchar(128) NOT NULL,
  subject_fingerprint varchar(64) NOT NULL,
  request_id uuid NOT NULL REFERENCES privacy.account_deletion_jobs(request_id),
  policy_id varchar(128) NOT NULL,
  recorded_at timestamptz NOT NULL,
  PRIMARY KEY (environment_id, subject_fingerprint)
);
ALTER TABLE privacy.account_deletion_jobs ENABLE ROW LEVEL SECURITY;
ALTER TABLE privacy.account_deletion_jobs FORCE ROW LEVEL SECURITY;
ALTER TABLE privacy.restore_exclusions ENABLE ROW LEVEL SECURITY;
ALTER TABLE privacy.restore_exclusions FORCE ROW LEVEL SECURITY;
REVOKE ALL ON ALL TABLES IN SCHEMA privacy FROM PUBLIC;
-- Intentionally NO RLS policies or grants: no worker can operate this schema
-- until a separate least-privilege security review and explicit authorization.
COMMIT;
-- Rollback is a reviewed forward fix, never DROP of journals/restore exclusions.
-- This file contains no DELETE, TRUNCATE or changes to existing financial rows.
