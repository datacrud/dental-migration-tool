using Microsoft.Data.SqlClient;
using DentalMigrationTool.Models;

namespace DentalMigrationTool.Services;

public class DentalServiceRepairService
{
    public async Task<DentalServiceRepairPreview> PreviewAsync(DbService db, string tenantId, int top = 200)
    {
        using var conn = db.OpenTargetAsync();

        var summarySql = """
            WITH Ranked AS (
                SELECT
                    ds.Id,
                    ds.TenantId,
                    ds.Name,
                    LOWER(LTRIM(RTRIM(ds.Name))) AS NormalizedName,
                    ds.Created,
                    ROW_NUMBER() OVER (
                        PARTITION BY ds.TenantId, LOWER(LTRIM(RTRIM(ds.Name)))
                        ORDER BY ISNULL(ds.Created, '9999-12-31T23:59:59.997') ASC, ds.Id ASC
                    ) AS Rn
                FROM dbo.DentalService ds
                WHERE ds.IsDeleted = 0
                  AND LOWER(CAST(ds.TenantId AS NVARCHAR(128))) = LOWER(@TenantId)
            ),
            Keepers AS (
                SELECT
                    TenantId,
                    NormalizedName,
                    Id AS KeeperId,
                    Name AS KeeperName
                FROM Ranked
                WHERE Rn = 1
            ),
            Dupes AS (
                SELECT
                    r.Id AS DuplicateId,
                    r.Name AS DuplicateName,
                    r.NormalizedName,
                    k.KeeperId,
                    k.KeeperName
                FROM Ranked r
                INNER JOIN Keepers k
                    ON k.TenantId = r.TenantId
                   AND k.NormalizedName = r.NormalizedName
                WHERE r.Rn > 1
            ),
            Map AS (
                SELECT
                    d.DuplicateId,
                    d.DuplicateName,
                    d.KeeperId,
                    d.KeeperName,
                    d.NormalizedName,
                    PrescriptionLinks = COUNT(DISTINCT dps.Id),
                    TreatmentLinks = COUNT(DISTINCT dts.Id)
                FROM Dupes d
                LEFT JOIN dbo.DentalPrescriptionService dps
                    ON dps.DentalServiceId = d.DuplicateId
                   AND dps.IsDeleted = 0
                   AND LOWER(CAST(dps.TenantId AS NVARCHAR(128))) = LOWER(@TenantId)
                LEFT JOIN dbo.DentalTreatmentService dts
                    ON dts.DentalServiceId = d.DuplicateId
                   AND dts.IsDeleted = 0
                   AND LOWER(CAST(dts.TenantId AS NVARCHAR(128))) = LOWER(@TenantId)
                GROUP BY
                    d.DuplicateId,
                    d.DuplicateName,
                    d.KeeperId,
                    d.KeeperName,
                    d.NormalizedName
            )
            SELECT
                DuplicateServiceRows = COUNT(*),
                DuplicateNameGroups = COUNT(DISTINCT NormalizedName),
                PrescriptionLinksToRepoint = ISNULL(SUM(PrescriptionLinks), 0),
                TreatmentLinksToRepoint = ISNULL(SUM(TreatmentLinks), 0)
            FROM Map;
            """;

        var summaryRows = await db.QueryAsync(conn, summarySql, new SqlParameter("@TenantId", tenantId));
        var summary = summaryRows.FirstOrDefault();

        var preview = new DentalServiceRepairPreview
        {
            TenantId = tenantId,
            DuplicateServiceRows = summary == null || summary["DuplicateServiceRows"] == DBNull.Value ? 0 : Convert.ToInt32(summary["DuplicateServiceRows"]),
            DuplicateNameGroups = summary == null || summary["DuplicateNameGroups"] == DBNull.Value ? 0 : Convert.ToInt32(summary["DuplicateNameGroups"]),
            PrescriptionLinksToRepoint = summary == null || summary["PrescriptionLinksToRepoint"] == DBNull.Value ? 0 : Convert.ToInt32(summary["PrescriptionLinksToRepoint"]),
            TreatmentLinksToRepoint = summary == null || summary["TreatmentLinksToRepoint"] == DBNull.Value ? 0 : Convert.ToInt32(summary["TreatmentLinksToRepoint"])
        };

        var topSql = """
            WITH Ranked AS (
                SELECT
                    ds.Id,
                    ds.TenantId,
                    ds.Name,
                    LOWER(LTRIM(RTRIM(ds.Name))) AS NormalizedName,
                    ds.Created,
                    ROW_NUMBER() OVER (
                        PARTITION BY ds.TenantId, LOWER(LTRIM(RTRIM(ds.Name)))
                        ORDER BY ISNULL(ds.Created, '9999-12-31T23:59:59.997') ASC, ds.Id ASC
                    ) AS Rn
                FROM dbo.DentalService ds
                WHERE ds.IsDeleted = 0
                  AND LOWER(CAST(ds.TenantId AS NVARCHAR(128))) = LOWER(@TenantId)
            ),
            Keepers AS (
                SELECT
                    TenantId,
                    NormalizedName,
                    Id AS KeeperId,
                    Name AS KeeperName
                FROM Ranked
                WHERE Rn = 1
            ),
            Dupes AS (
                SELECT
                    r.Id AS DuplicateId,
                    r.Name AS DuplicateName,
                    r.NormalizedName,
                    k.KeeperId,
                    k.KeeperName
                FROM Ranked r
                INNER JOIN Keepers k
                    ON k.TenantId = r.TenantId
                   AND k.NormalizedName = r.NormalizedName
                WHERE r.Rn > 1
            ),
            Map AS (
                SELECT
                    d.DuplicateId,
                    d.DuplicateName,
                    d.KeeperId,
                    d.KeeperName,
                    d.NormalizedName,
                    PrescriptionLinks = COUNT(DISTINCT dps.Id),
                    TreatmentLinks = COUNT(DISTINCT dts.Id)
                FROM Dupes d
                LEFT JOIN dbo.DentalPrescriptionService dps
                    ON dps.DentalServiceId = d.DuplicateId
                   AND dps.IsDeleted = 0
                   AND LOWER(CAST(dps.TenantId AS NVARCHAR(128))) = LOWER(@TenantId)
                LEFT JOIN dbo.DentalTreatmentService dts
                    ON dts.DentalServiceId = d.DuplicateId
                   AND dts.IsDeleted = 0
                   AND LOWER(CAST(dts.TenantId AS NVARCHAR(128))) = LOWER(@TenantId)
                GROUP BY
                    d.DuplicateId,
                    d.DuplicateName,
                    d.KeeperId,
                    d.KeeperName,
                    d.NormalizedName
            )
            SELECT TOP (@Top)
                NormalizedName,
                KeeperId,
                KeeperName,
                DuplicateId,
                DuplicateName,
                PrescriptionLinks,
                TreatmentLinks
            FROM Map
            ORDER BY NormalizedName, DuplicateId;
            """;

        var topRows = await db.QueryAsync(
            conn,
            topSql,
            new SqlParameter("@TenantId", tenantId),
            new SqlParameter("@Top", top));

        preview.TopRows = topRows.Select(r => new DentalServiceDuplicateRow
        {
            NormalizedName = r["NormalizedName"]?.ToString() ?? string.Empty,
            KeeperId = r["KeeperId"]?.ToString() ?? string.Empty,
            KeeperName = r["KeeperName"]?.ToString() ?? string.Empty,
            DuplicateId = r["DuplicateId"]?.ToString() ?? string.Empty,
            DuplicateName = r["DuplicateName"]?.ToString() ?? string.Empty,
            AffectedPrescriptionLinks = r["PrescriptionLinks"] == DBNull.Value ? 0 : Convert.ToInt32(r["PrescriptionLinks"]),
            AffectedTreatmentLinks = r["TreatmentLinks"] == DBNull.Value ? 0 : Convert.ToInt32(r["TreatmentLinks"])
        }).ToList();

        return preview;
    }

    public async Task<DentalServiceRepairResult> ApplyAsync(DbService db, string tenantId)
    {
        using var conn = db.OpenTargetAsync();
        await using var tx = await conn.BeginTransactionAsync();

        try
        {
            const string sql = """
                SET NOCOUNT ON;

                IF OBJECT_ID('tempdb..#Map') IS NOT NULL DROP TABLE #Map;

                WITH Ranked AS (
                    SELECT
                        ds.Id,
                        ds.TenantId,
                        ds.Name,
                        LOWER(LTRIM(RTRIM(ds.Name))) AS NormalizedName,
                        ds.Created,
                        ROW_NUMBER() OVER (
                            PARTITION BY ds.TenantId, LOWER(LTRIM(RTRIM(ds.Name)))
                            ORDER BY ISNULL(ds.Created, '9999-12-31T23:59:59.997') ASC, ds.Id ASC
                        ) AS Rn
                    FROM dbo.DentalService ds
                    WHERE ds.IsDeleted = 0
                      AND LOWER(CAST(ds.TenantId AS NVARCHAR(128))) = LOWER(@TenantId)
                ),
                Keepers AS (
                    SELECT
                        TenantId,
                        NormalizedName,
                        Id AS KeeperId
                    FROM Ranked
                    WHERE Rn = 1
                ),
                Dupes AS (
                    SELECT
                        r.Id AS DuplicateId,
                        k.KeeperId,
                        r.NormalizedName
                    FROM Ranked r
                    INNER JOIN Keepers k
                        ON k.TenantId = r.TenantId
                       AND k.NormalizedName = r.NormalizedName
                    WHERE r.Rn > 1
                )
                SELECT
                    d.DuplicateId,
                    d.KeeperId,
                    d.NormalizedName
                INTO #Map
                FROM Dupes d;

                UPDATE dps
                SET dps.DentalServiceId = m.KeeperId
                FROM dbo.DentalPrescriptionService dps
                INNER JOIN #Map m
                    ON m.DuplicateId = dps.DentalServiceId
                WHERE dps.IsDeleted = 0
                  AND LOWER(CAST(dps.TenantId AS NVARCHAR(128))) = LOWER(@TenantId);

                DECLARE @RepointedPrescription INT = @@ROWCOUNT;

                UPDATE dts
                SET dts.DentalServiceId = m.KeeperId
                FROM dbo.DentalTreatmentService dts
                INNER JOIN #Map m
                    ON m.DuplicateId = dts.DentalServiceId
                WHERE dts.IsDeleted = 0
                  AND LOWER(CAST(dts.TenantId AS NVARCHAR(128))) = LOWER(@TenantId);

                DECLARE @RepointedTreatment INT = @@ROWCOUNT;

                UPDATE ds
                SET
                    ds.IsDeleted = 1,
                    ds.Modified = SYSUTCDATETIME(),
                    ds.ModifiedBy = NULL
                FROM dbo.DentalService ds
                INNER JOIN #Map m
                    ON m.DuplicateId = ds.Id
                WHERE ds.IsDeleted = 0
                  AND LOWER(CAST(ds.TenantId AS NVARCHAR(128))) = LOWER(@TenantId);

                DECLARE @SoftDeleted INT = @@ROWCOUNT;
                DECLARE @Dupes INT = (SELECT COUNT(*) FROM #Map);

                SELECT
                    DuplicateRowsDetected = @Dupes,
                    RepointedPrescriptionServiceLinks = @RepointedPrescription,
                    RepointedTreatmentServiceLinks = @RepointedTreatment,
                    SoftDeletedDuplicateServices = @SoftDeleted;
                """;

            await using var cmd = new SqlCommand(sql, conn, (SqlTransaction)tx)
            {
                CommandTimeout = 300
            };
            cmd.Parameters.AddRange(new[] { new SqlParameter("@TenantId", tenantId) });

            var result = new DentalServiceRepairResult
            {
                TenantId = tenantId
            };

            await using (var reader = await cmd.ExecuteReaderAsync())
            {
                if (await reader.ReadAsync())
                {
                    result.DuplicateRowsDetected = reader["DuplicateRowsDetected"] == DBNull.Value ? 0 : Convert.ToInt32(reader["DuplicateRowsDetected"]);
                    result.RepointedPrescriptionServiceLinks = reader["RepointedPrescriptionServiceLinks"] == DBNull.Value ? 0 : Convert.ToInt32(reader["RepointedPrescriptionServiceLinks"]);
                    result.RepointedTreatmentServiceLinks = reader["RepointedTreatmentServiceLinks"] == DBNull.Value ? 0 : Convert.ToInt32(reader["RepointedTreatmentServiceLinks"]);
                    result.SoftDeletedDuplicateServices = reader["SoftDeletedDuplicateServices"] == DBNull.Value ? 0 : Convert.ToInt32(reader["SoftDeletedDuplicateServices"]);
                }
            }

            await tx.CommitAsync();
            return result;
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }
}
