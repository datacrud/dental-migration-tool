using Microsoft.Data.SqlClient;
using DentalMigrationTool.Models;

namespace DentalMigrationTool.Services;

public class MigrationRunner
{
    public async Task<List<StepResult>> RunAsync(
        MigrationConfig config,
        DbService db,
        Action<string> log)
    {
        var results = new List<StepResult>();
        var src = config.SourceDatabase;
        var now = DateTime.UtcNow;

        using var conn = db.OpenTargetAsync();

        // ── Step 1: Medical Conditions ───────────────────────────────────────
        log("Step 1: Migrating Medical Conditions...");
        {
            var sql = $"""
                INSERT INTO dbo.MedicalCondition
                    (Id, Name, IsEnabled, BranchId, CompanyId, TenantId,
                     Active, [Order], Created, CreatedBy, IsDeleted)
                SELECT
                    LOWER(CAST(src.Id AS NVARCHAR(128))),
                    src.Name,
                    1,
                    @BranchId,
                    @CompanyId,
                    @TenantId,
                    1,
                    ROW_NUMBER() OVER (ORDER BY src.Name),
                    ISNULL(src.Created, @Now),
                    @CreatedBy,
                    0
                FROM [{src}].dbo.MedicalInfo src
                WHERE NOT EXISTS (
                    SELECT 1 FROM dbo.MedicalCondition tgt
                    WHERE tgt.Id = LOWER(CAST(src.Id AS NVARCHAR(128)))
                )
                AND NOT EXISTS (
                    SELECT 1 FROM dbo.MedicalCondition tgt
                    WHERE tgt.TenantId = @TenantId
                      AND tgt.IsDeleted = 0
                      AND LOWER(LTRIM(RTRIM(tgt.Name))) = LOWER(LTRIM(RTRIM(src.Name)))
                )
                """;

            int inserted = await db.NonQueryAsync(conn, sql,
                P("@BranchId", config.BranchId),
                P("@CompanyId", config.CompanyId),
                P("@TenantId", config.TenantId),
                P("@Now", now),
                P("@CreatedBy", config.CreatedBy));

            int total = await db.ScalarAsync<int>(conn,
                $"SELECT COUNT(*) FROM [{src}].dbo.MedicalInfo");
            int skipped = total - inserted;

            results.Add(new StepResult { StepName = "Medical Conditions", Inserted = inserted, Skipped = skipped });
            log($"  → Inserted: {inserted}, Skipped: {skipped}");
        }

        // ── Step 2: Dental Services ──────────────────────────────────────────
        log("Step 2: Migrating Dental Services...");
        {
            var sql = $"""
                INSERT INTO dbo.DentalService
                    (Id, Code, Name, Category, Charge, Note, IsEnabled,
                     BranchId, CompanyId, TenantId, Active, [Order], Created, CreatedBy, IsDeleted)
                SELECT
                    LOWER(CAST(src.Id AS NVARCHAR(128))),
                    'SVC-' + RIGHT('00000' + CAST(ROW_NUMBER() OVER (ORDER BY src.Name) AS NVARCHAR(10)), 5),
                    src.Name,
                    NULL,                           -- Category: not in source
                    TRY_CAST(src.Charge AS FLOAT),
                    NULL,                           -- Note: not in source
                    1,
                    @BranchId,
                    @CompanyId,
                    @TenantId,
                    1,
                    ROW_NUMBER() OVER (ORDER BY src.Name),
                    ISNULL(src.Created, @Now),
                    @CreatedBy,
                    0
                FROM [{src}].dbo.MedicalService src
                WHERE NOT EXISTS (
                    SELECT 1 FROM dbo.DentalService tgt
                    WHERE tgt.Id = LOWER(CAST(src.Id AS NVARCHAR(128)))
                )
                AND NOT EXISTS (
                    SELECT 1 FROM dbo.DentalService tgt
                    WHERE tgt.TenantId = @TenantId
                      AND tgt.IsDeleted = 0
                      AND LOWER(LTRIM(RTRIM(tgt.Name))) = LOWER(LTRIM(RTRIM(src.Name)))
                )
                """;

            int inserted = await db.NonQueryAsync(conn, sql,
                P("@BranchId", config.BranchId),
                P("@CompanyId", config.CompanyId),
                P("@TenantId", config.TenantId),
                P("@Now", now),
                P("@CreatedBy", config.CreatedBy));

            int total = await db.ScalarAsync<int>(conn,
                $"SELECT COUNT(*) FROM [{src}].dbo.MedicalService");
            int skipped = total - inserted;

            results.Add(new StepResult { StepName = "Dental Services", Inserted = inserted, Skipped = skipped });
            log($"  → Inserted: {inserted}, Skipped: {skipped}");
        }

        // ── Step 3: Dental Patients ──────────────────────────────────────────
        log("Step 3: Migrating Dental Patients...");
        {
            var sql = $"""
                INSERT INTO dbo.DentalPatient
                    (Id, Code, LegacyCode, Name, Age, Gender, Phone, Email,
                     Address, Note, BranchId, CompanyId, TenantId,
                     Active, [Order], Created, CreatedBy, IsDeleted)
                SELECT
                    LOWER(CAST(src.Id AS NVARCHAR(128))),
                    NULL,
                    src.Code,
                    src.Name,
                    src.Age,
                    src.Gender,
                    src.Phone,
                    src.Email,
                    src.Address,
                    src.Note,
                    @BranchId,
                    @CompanyId,
                    @TenantId,
                    1,
                    ROW_NUMBER() OVER (ORDER BY src.Name),
                    ISNULL(src.Created, @Now),
                    @CreatedBy,
                    0
                FROM [{src}].dbo.Patient src
                WHERE NOT EXISTS (
                    SELECT 1 FROM dbo.DentalPatient tgt
                    WHERE tgt.Id = LOWER(CAST(src.Id AS NVARCHAR(128)))
                )
                """;

            int inserted = await db.NonQueryAsync(conn, sql,
                P("@BranchId", config.BranchId),
                P("@CompanyId", config.CompanyId),
                P("@TenantId", config.TenantId),
                P("@Now", now),
                P("@CreatedBy", config.CreatedBy));

            int total = await db.ScalarAsync<int>(conn,
                $"SELECT COUNT(*) FROM [{src}].dbo.Patient");
            int skipped = total - inserted;

            results.Add(new StepResult { StepName = "Dental Patients", Inserted = inserted, Skipped = skipped });
            log($"  → Inserted: {inserted}, Skipped: {skipped}");
        }

        // ── Step 4: Dental Prescriptions ────────────────────────────────────
        log("Step 4: Migrating Dental Prescriptions...");
        {
            var sql = $"""
                INSERT INTO dbo.DentalPrescription
                    (Id, Code, LegacyCode, DentalPatientId, DentalTreatmentId, DoctorId, VisitDate,
                     TotalCharge, DiscountPercent, DiscountAmount, FixedDiscount,
                     TotalDiscount, TotalPayable, TotalPaid, TotalDue,
                     PaymentMethod, BankId, Note, DentalPrescriptionStatus,
                     BranchId, CompanyId, TenantId, Active, [Order], Created, CreatedBy, IsDeleted)
                SELECT
                    LOWER(CAST(src.Id AS NVARCHAR(128))),
                    src.Code,
                    src.Code,
                    LOWER(CAST(src.PatientId AS NVARCHAR(128))),
                    NULL,
                    @DefaultDoctorId,
                    ISNULL(src.Created, @Now),
                    ISNULL(src.TotalCharge, 0),
                    ISNULL(src.DiscountPercent, 0),
                    ISNULL(src.DiscountAmount, 0),
                    ISNULL(src.FixedDiscount, 0),
                    ISNULL(src.DiscountAmount, 0) + ISNULL(src.FixedDiscount, 0),
                    ISNULL(src.TotalPayable, 0),
                    ISNULL(src.TotalPaid, 0),
                    ISNULL(src.TotalDue, 0),
                    'Cash',                         -- PaymentMethod: source had none, default Cash
                    NULL,
                    NULL,
                    CASE src.StatusId WHEN 2 THEN 2 ELSE 1 END,
                    @BranchId,
                    @CompanyId,
                    @TenantId,
                    1,
                    ROW_NUMBER() OVER (ORDER BY src.Created),
                    ISNULL(src.Created, @Now),
                    @CreatedBy,
                    0
                FROM [{src}].dbo.Prescription src
                WHERE NOT EXISTS (
                    SELECT 1 FROM dbo.DentalPrescription tgt
                    WHERE tgt.Id = LOWER(CAST(src.Id AS NVARCHAR(128)))
                )
                AND EXISTS (
                    SELECT 1 FROM dbo.DentalPatient dp
                    WHERE dp.Id = LOWER(CAST(src.PatientId AS NVARCHAR(128)))
                      AND dp.TenantId = @TenantId
                )
                """;

            int inserted = await db.NonQueryAsync(conn, sql,
                P("@BranchId", config.BranchId),
                P("@CompanyId", config.CompanyId),
                P("@TenantId", config.TenantId),
                P("@Now", now),
                P("@DefaultDoctorId", config.DefaultDoctorId),
                P("@CreatedBy", config.CreatedBy));

            int total = await db.ScalarAsync<int>(conn,
                $"SELECT COUNT(*) FROM [{src}].dbo.Prescription");
            int skipped = total - inserted;

            // Only warn about truly orphaned prescriptions (patient not in target DB at all)
            int orphaned = await db.ScalarAsync<int>(conn, $"""
                SELECT COUNT(*) FROM [{src}].dbo.Prescription src
                WHERE NOT EXISTS (
                    SELECT 1 FROM dbo.DentalPatient dp
                    WHERE dp.Id = LOWER(CAST(src.PatientId AS NVARCHAR(128)))
                      AND dp.TenantId = @TenantId
                )
                """, P("@TenantId", config.TenantId));

            string? warning = orphaned > 0
                ? $"{orphaned} prescription(s) have no matching patient — check source data"
                : null;

            // Patch already-migrated prescriptions that have NULL PaymentMethod
            int patched = await db.NonQueryAsync(conn,
                """
                UPDATE dbo.DentalPrescription
                SET PaymentMethod = 'Cash'
                WHERE TenantId = @TenantId
                  AND IsDeleted = 0
                  AND PaymentMethod IS NULL
                """,
                P("@TenantId", config.TenantId));

            if (patched > 0)
                log($"  → Patched PaymentMethod=Cash on {patched} existing prescription(s)");

            // Patch already-migrated prescriptions that have NULL DoctorId
            int patchedDoc = await db.NonQueryAsync(conn,
                """
                UPDATE dbo.DentalPrescription
                SET DoctorId = @DefaultDoctorId
                WHERE TenantId = @TenantId
                  AND IsDeleted = 0
                  AND DoctorId IS NULL
                """,
                P("@DefaultDoctorId", config.DefaultDoctorId),
                P("@TenantId", config.TenantId));

            if (patchedDoc > 0)
                log($"  → Patched DoctorId on {patchedDoc} existing prescription(s)");

            // Close prescriptions that have no outstanding due amount
            int closed = await db.NonQueryAsync(conn,
                """
                UPDATE dbo.DentalPrescription
                SET DentalPrescriptionStatus = 2
                WHERE TenantId = @TenantId
                  AND IsDeleted = 0
                  AND ISNULL(TotalDue, 0) = 0
                  AND DentalPrescriptionStatus <> 2
                """,
                P("@TenantId", config.TenantId));

            if (closed > 0)
                log($"  → Closed {closed} prescription(s) with no outstanding due");

            results.Add(new StepResult { StepName = "Dental Prescriptions", Inserted = inserted, Skipped = skipped, Warning = warning });
            log($"  → Inserted: {inserted}, Skipped: {skipped}");
        }

        // ── Step 5: Prescription Services ───────────────────────────────────
        log("Step 5: Migrating Prescription Services...");
        {
            var sql = $"""
                INSERT INTO dbo.DentalPrescriptionService
                    (Id, DentalPrescriptionId, DentalPatientId, DentalServiceId,
                     ToothNumber, ToothSurface, Quantity, UnitCharge, LineTotal,
                     BranchId, CompanyId, TenantId, Active, [Order], Created, CreatedBy, IsDeleted)
                SELECT
                    LOWER(CAST(src.Id AS NVARCHAR(128))),
                    LOWER(CAST(src.PrescriptionId AS NVARCHAR(128))),
                    LOWER(CAST(src.PatientId AS NVARCHAR(128))),
                    map.TargetDentalServiceId,
                    NULL,
                    NULL,
                    ISNULL(src.Quantity, 1),
                    ISNULL(TRY_CAST(svc.Charge AS FLOAT), 0),
                    ISNULL(src.Quantity, 1) * ISNULL(TRY_CAST(svc.Charge AS FLOAT), 0),
                    @BranchId,
                    @CompanyId,
                    @TenantId,
                    1,
                    ROW_NUMBER() OVER (ORDER BY src.Created),
                    ISNULL(src.Created, @Now),
                    @CreatedBy,
                    0
                FROM [{src}].dbo.PatientMedicalService src
                LEFT JOIN [{src}].dbo.MedicalService svc
                    ON svc.Id = src.MedicalServiceId
                OUTER APPLY (
                    SELECT TOP 1 ds.Id AS TargetDentalServiceId
                    FROM dbo.DentalService ds
                    WHERE ds.TenantId = @TenantId
                      AND ds.IsDeleted = 0
                      AND (
                           ds.Id = LOWER(CAST(src.MedicalServiceId AS NVARCHAR(128)))
                        OR LOWER(LTRIM(RTRIM(ds.Name))) = LOWER(LTRIM(RTRIM(svc.Name)))
                      )
                    ORDER BY CASE
                        WHEN ds.Id = LOWER(CAST(src.MedicalServiceId AS NVARCHAR(128))) THEN 0
                        ELSE 1
                    END
                ) map
                WHERE NOT EXISTS (
                    SELECT 1 FROM dbo.DentalPrescriptionService tgt
                    WHERE tgt.Id = LOWER(CAST(src.Id AS NVARCHAR(128)))
                )
                AND EXISTS (
                    SELECT 1 FROM dbo.DentalPrescription dp
                    WHERE dp.Id = LOWER(CAST(src.PrescriptionId AS NVARCHAR(128)))
                      AND dp.TenantId = @TenantId
                )
                                AND map.TargetDentalServiceId IS NOT NULL
                """;

            int inserted = await db.NonQueryAsync(conn, sql,
                P("@BranchId", config.BranchId),
                P("@CompanyId", config.CompanyId),
                P("@TenantId", config.TenantId),
                P("@Now", now),
                P("@CreatedBy", config.CreatedBy));

            int total = await db.ScalarAsync<int>(conn,
                $"SELECT COUNT(*) FROM [{src}].dbo.PatientMedicalService");
            int skipped = total - inserted;

            results.Add(new StepResult { StepName = "Prescription Services", Inserted = inserted, Skipped = skipped });
            log($"  → Inserted: {inserted}, Skipped: {skipped}");
        }

        // ── Step 6: Appointments ─────────────────────────────────────────────
        log("Step 6: Migrating Appointments...");
        {
            // Build CASE expression from DoctorMap (GUIDs only — safe to interpolate)
            string doctorCase = BuildDoctorCaseExpression(config);

            var sql = $"""
                INSERT INTO dbo.DentalAppointment
                    (Id, Code, DentalPatientId, PatientName, DoctorId,
                     AppointmentDate, AppointmentTime, Note, DentalAppointmentStatus,
                     BranchId, CompanyId, TenantId, Active, [Order], Created, CreatedBy, IsDeleted)
                SELECT
                    LOWER(CAST(src.Id AS NVARCHAR(128))),
                    src.Code,
                    NULL,
                    src.PatientNameOrId,
                    {doctorCase},
                    CAST(src.[Date] AS DATE),
                    CAST(src.[Time] AS TIME),
                    NULL,
                    CASE src.StatusId
                        WHEN 1 THEN 1
                        WHEN 2 THEN 2
                        WHEN 3 THEN 3
                        WHEN 4 THEN 4
                        ELSE 1
                    END,
                    @BranchId,
                    @CompanyId,
                    @TenantId,
                    1,
                    ROW_NUMBER() OVER (ORDER BY src.Created),
                    ISNULL(src.Created, @Now),
                    @CreatedBy,
                    0
                FROM [{src}].dbo.Appointment src
                WHERE NOT EXISTS (
                    SELECT 1 FROM dbo.DentalAppointment tgt
                    WHERE tgt.Id = LOWER(CAST(src.Id AS NVARCHAR(128)))
                )
                """;

            int inserted = await db.NonQueryAsync(conn, sql,
                P("@BranchId", config.BranchId),
                P("@CompanyId", config.CompanyId),
                P("@TenantId", config.TenantId),
                P("@Now", now),
                P("@DefaultDoctorId", config.DefaultDoctorId),
                P("@CreatedBy", config.CreatedBy));

            int total = await db.ScalarAsync<int>(conn,
                $"SELECT COUNT(*) FROM [{src}].dbo.Appointment");
            int skipped = total - inserted;

            results.Add(new StepResult { StepName = "Appointments", Inserted = inserted, Skipped = skipped });
            log($"  → Inserted: {inserted}, Skipped: {skipped}");
        }

        // ── Step 7: Prescription Payments ────────────────────────────────────
        log("Step 7: Migrating Prescription Payments...");
        {
            var sql = $"""
                INSERT INTO dbo.DentalPrescriptionPayment
                    (Id, DentalPrescriptionId, Amount, PaymentMethod, Note, PaidAt,
                     BranchId, CompanyId, TenantId, Active, [Order], Created, CreatedBy, IsDeleted)
                SELECT
                    LOWER(CAST(src.Id AS NVARCHAR(128))),
                    LOWER(CAST(src.PrescriptionId AS NVARCHAR(128))),
                    ISNULL(src.Amount, 0),
                    'Cash',
                    src.Comment,
                    ISNULL(src.Created, @Now),
                    @BranchId,
                    @CompanyId,
                    @TenantId,
                    1,
                    ROW_NUMBER() OVER (ORDER BY src.Created),
                    ISNULL(src.Created, @Now),
                    @CreatedBy,
                    0
                FROM [{src}].dbo.Payment src
                WHERE NOT EXISTS (
                    SELECT 1 FROM dbo.DentalPrescriptionPayment tgt
                    WHERE tgt.Id = LOWER(CAST(src.Id AS NVARCHAR(128)))
                )
                AND EXISTS (
                    SELECT 1 FROM dbo.DentalPrescription dp
                    WHERE dp.Id = LOWER(CAST(src.PrescriptionId AS NVARCHAR(128)))
                      AND dp.TenantId = @TenantId
                )
                """;

            int inserted = await db.NonQueryAsync(conn, sql,
                P("@BranchId", config.BranchId),
                P("@CompanyId", config.CompanyId),
                P("@TenantId", config.TenantId),
                P("@Now", now),
                P("@CreatedBy", config.CreatedBy));

            int total = await db.ScalarAsync<int>(conn,
                $"SELECT COUNT(*) FROM [{src}].dbo.Payment");
            int skipped = total - inserted;

            results.Add(new StepResult { StepName = "Prescription Payments", Inserted = inserted, Skipped = skipped });
            log($"  → Inserted: {inserted}, Skipped: {skipped}");
        }

        // ── Step 8: Synthesize Treatments ────────────────────────────────────
        log("Step 8: Synthesizing Legacy Treatments...");
        {
            var sqlTreatments = """
                INSERT INTO dbo.DentalTreatment
                    (Id, Code, DentalPatientId, DoctorId, Diagnosis, Note,
                     DentalTreatmentStatus, StartDate, CompletedDate,
                     IsApprovedByPatient, ApprovedDate, TotalPlannedCost,
                     BranchId, CompanyId, TenantId, Active, [Order], Created, CreatedBy, IsDeleted)
                SELECT
                    LOWER(CAST(NEWID() AS NVARCHAR(128))),
                    'LEGACY-' + LEFT(dp.Id, 8),
                    dp.Id,
                    @DefaultDoctorId,
                    'Migrated from legacy system',
                    NULL,
                    2,
                    MIN(prx.VisitDate),
                    MAX(prx.VisitDate),
                    1,
                    MAX(prx.VisitDate),
                    SUM(ISNULL(prx.TotalPayable, 0)),
                    @BranchId,
                    @CompanyId,
                    @TenantId,
                    1,
                    ROW_NUMBER() OVER (ORDER BY dp.Id),
                    @Now,
                    @CreatedBy,
                    0
                FROM dbo.DentalPatient dp
                INNER JOIN dbo.DentalPrescription prx
                    ON prx.DentalPatientId = dp.Id
                   AND prx.TenantId = @TenantId
                WHERE dp.TenantId = @TenantId
                  AND NOT EXISTS (
                      SELECT 1 FROM dbo.DentalTreatment dt
                      WHERE dt.DentalPatientId = dp.Id
                        AND dt.TenantId = @TenantId
                        AND dt.Code LIKE 'LEGACY-%'
                  )
                GROUP BY dp.Id
                """;

            int insertedTreatments = await db.NonQueryAsync(conn, sqlTreatments,
                P("@BranchId", config.BranchId),
                P("@CompanyId", config.CompanyId),
                P("@TenantId", config.TenantId),
                P("@Now", now),
                P("@DefaultDoctorId", config.DefaultDoctorId),
                P("@CreatedBy", config.CreatedBy));

            log($"  → Treatments inserted: {insertedTreatments}");

            // Patch already-migrated treatments that have NULL DoctorId
            int patchedTreatDoc = await db.NonQueryAsync(conn,
                """
                UPDATE dbo.DentalTreatment
                SET DoctorId = @DefaultDoctorId
                WHERE TenantId = @TenantId
                  AND IsDeleted = 0
                  AND Code LIKE 'LEGACY-%'
                  AND DoctorId IS NULL
                """,
                P("@DefaultDoctorId", config.DefaultDoctorId),
                P("@TenantId", config.TenantId));

            if (patchedTreatDoc > 0)
                log($"  → Patched DoctorId on {patchedTreatDoc} existing treatment(s)");

            // Step 8b: Link prescriptions to their legacy treatment
            log("Step 8b: Linking prescriptions to treatments...");
            var sqlLink = """
                UPDATE prx
                SET prx.DentalTreatmentId = dt.Id
                FROM dbo.DentalPrescription prx
                INNER JOIN dbo.DentalTreatment dt
                    ON dt.DentalPatientId = prx.DentalPatientId
                   AND dt.TenantId = @TenantId
                   AND dt.Code LIKE 'LEGACY-%'
                WHERE prx.TenantId = @TenantId
                  AND prx.DentalTreatmentId IS NULL
                """;

            int linked = await db.NonQueryAsync(conn, sqlLink,
                P("@TenantId", config.TenantId));

            results.Add(new StepResult
            {
                StepName = "Legacy Treatments",
                Inserted = insertedTreatments,
                Skipped = 0,
                Warning = linked > 0 ? $"Linked {linked} prescriptions to treatments" : null
            });
            log($"  → Prescriptions linked: {linked}");
        }

        // ── Step 9: Treatment Services ───────────────────────────────────────
        log("Step 9: Aggregating Treatment Services...");
        {
            var sqlTreatmentServices = """
                INSERT INTO dbo.DentalTreatmentService
                    (Id, DentalTreatmentId, DentalPatientId, DentalServiceId,
                     ToothNumber, ToothSurface, Quantity, UnitCharge, LineTotal,
                     BranchId, CompanyId, TenantId, Active, [Order], Created, CreatedBy, IsDeleted)
                SELECT
                    LOWER(CAST(NEWID() AS NVARCHAR(128))),
                    dt.Id,
                    dt.DentalPatientId,
                    ps.DentalServiceId,
                    NULL,
                    NULL,
                    SUM(ISNULL(ps.Quantity, 1)),
                    MAX(ISNULL(ps.UnitCharge, 0)),
                    SUM(ISNULL(ps.Quantity, 1)) * MAX(ISNULL(ps.UnitCharge, 0)),
                    @BranchId,
                    @CompanyId,
                    @TenantId,
                    1,
                    ROW_NUMBER() OVER (ORDER BY dt.Id, ps.DentalServiceId),
                    @Now,
                    @CreatedBy,
                    0
                FROM dbo.DentalTreatment dt
                INNER JOIN dbo.DentalPrescription prx
                    ON prx.DentalTreatmentId = dt.Id
                   AND prx.TenantId = @TenantId
                INNER JOIN dbo.DentalPrescriptionService ps
                    ON ps.DentalPrescriptionId = prx.Id
                   AND ps.TenantId = @TenantId
                WHERE dt.TenantId = @TenantId
                  AND dt.Code LIKE 'LEGACY-%'
                GROUP BY dt.Id, dt.DentalPatientId, ps.DentalServiceId
                HAVING NOT EXISTS (
                    SELECT 1 FROM dbo.DentalTreatmentService ts
                    WHERE ts.DentalTreatmentId = dt.Id
                      AND ts.DentalServiceId = ps.DentalServiceId
                )
                """;

            int inserted = await db.NonQueryAsync(conn, sqlTreatmentServices,
                P("@BranchId", config.BranchId),
                P("@CompanyId", config.CompanyId),
                P("@TenantId", config.TenantId),
                P("@Now", now),
                P("@CreatedBy", config.CreatedBy));

            results.Add(new StepResult { StepName = "Treatment Services", Inserted = inserted, Skipped = 0 });
            log($"  → Inserted: {inserted}");
        }

        // ── Step 10: Patient Medical Conditions ─────────────────────────────────
        log("Step 10: Migrating Patient Medical Conditions...");
        {
            var sql = $"""
                INSERT INTO dbo.DentalPatientMedicalCondition
                    (Id, DentalPatientId, MedicalConditionId,
                     BranchId, CompanyId, TenantId, Active, [Order], Created, CreatedBy, IsDeleted)
                SELECT
                    LOWER(CAST(src.Id AS NVARCHAR(128))),
                    LOWER(CAST(src.PatientId AS NVARCHAR(128))),
                    map.TargetMedicalConditionId,
                    @BranchId,
                    @CompanyId,
                    @TenantId,
                    1,
                    ROW_NUMBER() OVER (ORDER BY src.PatientId),
                    @Now,
                    @CreatedBy,
                    0
                FROM [{src}].dbo.PatientMedicalInfo src
                INNER JOIN [{src}].dbo.MedicalInfo mi
                    ON mi.Id = src.MedicalInfoId
                OUTER APPLY (
                    SELECT TOP 1 mc.Id AS TargetMedicalConditionId
                    FROM dbo.MedicalCondition mc
                    WHERE mc.TenantId = @TenantId
                      AND mc.IsDeleted = 0
                      AND (
                           mc.Id = LOWER(CAST(src.MedicalInfoId AS NVARCHAR(128)))
                        OR LOWER(LTRIM(RTRIM(mc.Name))) = LOWER(LTRIM(RTRIM(mi.Name)))
                      )
                    ORDER BY CASE
                        WHEN mc.Id = LOWER(CAST(src.MedicalInfoId AS NVARCHAR(128))) THEN 0
                        ELSE 1
                    END
                ) map
                WHERE NOT EXISTS (
                    SELECT 1 FROM dbo.DentalPatientMedicalCondition tgt
                    WHERE tgt.Id = LOWER(CAST(src.Id AS NVARCHAR(128)))
                )
                AND EXISTS (
                    SELECT 1 FROM dbo.DentalPatient dp
                    WHERE dp.Id = LOWER(CAST(src.PatientId AS NVARCHAR(128)))
                      AND dp.TenantId = @TenantId
                )
                                AND map.TargetMedicalConditionId IS NOT NULL
                """;

            int inserted = await db.NonQueryAsync(conn, sql,
                P("@BranchId", config.BranchId),
                P("@CompanyId", config.CompanyId),
                P("@TenantId", config.TenantId),
                P("@Now", now),
                P("@CreatedBy", config.CreatedBy));

            int total = await db.ScalarAsync<int>(conn,
                $"SELECT COUNT(*) FROM [{src}].dbo.PatientMedicalInfo");
            int skipped = total - inserted;

            results.Add(new StepResult { StepName = "Patient Medical Conditions", Inserted = inserted, Skipped = skipped });
            log($"  → Inserted: {inserted}, Skipped: {skipped}");
        }

        return results;
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static SqlParameter P(string name, object? value) =>
        new(name, value ?? DBNull.Value);

    private static string BuildDoctorCaseExpression(MigrationConfig config)
    {
        if (config.DoctorMap.Count == 0)
        {
            return $"'{config.DefaultDoctorId}'";
        }

        var sb = new System.Text.StringBuilder();
        sb.AppendLine("CASE LOWER(CAST(src.DoctorId AS NVARCHAR(128)))");

        foreach (var (srcId, tgtId) in config.DoctorMap)
        {
            // Only GUIDs here — safe to interpolate
            sb.AppendLine($"  WHEN '{srcId.ToLower()}' THEN '{tgtId.ToLower()}'");
        }

        sb.Append($"  ELSE '{config.DefaultDoctorId.ToLower()}' END");
        return sb.ToString();
    }
}
