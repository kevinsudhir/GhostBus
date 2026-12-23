# 7. PostgreSQL instead of SQL Server

**Context.** GhostBus has to start with one command, on a laptop with little free memory, and on newer Macs and other ARM computers.

**Decision.** Use PostgreSQL, with the PostGIS add-on for storing route lines.

**Why.** It is small. In a 30-minute run of the demo, the database peaked at 246 MB, inside a 512 MB limit. SQL Server [needs at least 2 GB](https://learn.microsoft.com/en-us/sql/linux/install-upgrade/quickstart-install-docker) to start in Docker, and Microsoft supports its image only on Intel and AMD processors. PostgreSQL is also free for any use.

**Alternatives.** SQL Server would do the job, and it stores map shapes without an add-on. Microsoft's [Azure SQL Database container](https://learn.microsoft.com/en-us/azure/azure-sql/database/azure-sql-database-container-quickstart) does run on ARM, but in December 2026 it was still a preview, meant for development and testing.

**Drawbacks.** A team that already runs SQL Server would have a second database to look after. Switching later would mean new migrations and changes to the storage code and its tests. The rules would stay the same, because `GhostBus.Core` never refers to a database.
