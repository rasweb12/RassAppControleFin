-- REVIEW/ISOLATED VALIDATION ONLY. Not an EF migration; never auto-applied.
-- Extends the prepared journal, not FIN04 migration 23. No production ACLs enabled.
CREATE TABLE IF NOT EXISTS privacy.deletion_access_blocks (
  environment_id varchar(128) NOT NULL,
  subject_fingerprint varchar(64) NOT NULL CHECK (subject_fingerprint ~ '^[0-9A-F]{64}$'),
  request_id uuid NOT NULL REFERENCES privacy.account_deletion_jobs(request_id),
  recorded_at timestamptz NOT NULL,
  PRIMARY KEY (environment_id, subject_fingerprint)
);
ALTER TABLE privacy.deletion_access_blocks ENABLE ROW LEVEL SECURITY;
ALTER TABLE privacy.deletion_access_blocks FORCE ROW LEVEL SECURITY;
REVOKE ALL ON privacy.deletion_access_blocks FROM PUBLIC;
-- A scoped worker needs INSERT/SELECT only; runtime enforcement needs a separately
-- reviewed SELECT policy and API/session integration. Neither is enabled here.
