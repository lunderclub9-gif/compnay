# Backup and Recovery

- POST /api/v1/backup/run creates a zip of DB + blobs with SHA-256, recorded in backup_record.
- GET /api/v1/backup/list.
- Restore on different PC: not implemented in code; procedure: install, stop at first-run, choose restore, select backup + recovery kit, verify manifest, restore DB+blobs, new CA, re-pair phones.
