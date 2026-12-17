# Database backup and restore

Commands assume SQL Server on the same machine and Windows sign-in. Replace names in angle brackets. The backup folder must be writable by the SQL Server service. Check which server and database you are connected to before every command.

The backup, verify, restore and checksum steps were run on a disposable database on 18 December 2026. They have not been run on `RabbentDb`.

## Before any upgrade

Stop the API, then back up:

```powershell
sqlcmd -S ".\SQLEXPRESS" -E -C -b -Q "BACKUP DATABASE [RabbentDb] TO DISK = N'<folder>\RabbentDb_before_upgrade.bak' WITH COPY_ONLY, CHECKSUM"
```

Check that the file is readable:

```powershell
sqlcmd -S ".\SQLEXPRESS" -E -C -b -Q "RESTORE VERIFYONLY FROM DISK = N'<folder>\RabbentDb_before_upgrade.bak' WITH CHECKSUM"
```

Copy the file to another disk or cloud storage. Only a test restore proves a backup works.

## Test restore and upgrade rehearsal

Restore under a **new** name, never over the original. List the logical file names first:

```powershell
sqlcmd -S ".\SQLEXPRESS" -E -C -Q "RESTORE FILELISTONLY FROM DISK = N'<folder>\RabbentDb_before_upgrade.bak'"
```

```powershell
sqlcmd -S ".\SQLEXPRESS" -E -C -b -Q "RESTORE DATABASE [Rabbent_Rehearsal] FROM DISK = N'<folder>\RabbentDb_before_upgrade.bak' WITH MOVE N'<data name>' TO N'<data folder>\Rabbent_Rehearsal.mdf', MOVE N'<log name>' TO N'<data folder>\Rabbent_Rehearsal_log.ldf', CHECKSUM"
```

Apply the upgrade script from [DEPLOYMENT_GUIDE.md](DEPLOYMENT_GUIDE.md) to `Rabbent_Rehearsal`, then compare row counts and order totals with the original.

## Going back after a failed upgrade

Stop the API and restore the backup over the damaged database, using `WITH REPLACE`. This discards everything since the backup, so keep a copy of the damaged database first. Run the previous application version with it.

## Regular backups

- SQL Server Express has no built-in scheduler: use Windows Task Scheduler for a nightly full backup. Managed databases such as Azure SQL back up automatically; check the retention period.
- Keep at least one copy off the server.
- **Uploaded files are not in the database.** Back up the `Storage:LocalPath` folder at the same time, or turn on blob soft delete in Azure. Take the database backup first, so every file it mentions is in the file backup.
- Backups contain customer addresses and payment receipts. Encrypt them and limit access.
- Do a test restore every few months.
