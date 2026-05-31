namespace DentalMigrationTool.Models;

public class TenantInfo
{
    public string Id { get; set; } = string.Empty;
    public string TenancyName { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int? BusinessType { get; set; }
}

public class CompanyInfo
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}

public class BranchInfo
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}

public class EmployeeInfo
{
    public string Id { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
}

public class DoctorInfo
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}

public class StepResult
{
    public string StepName { get; set; } = string.Empty;
    public int Inserted { get; set; }
    public int Skipped { get; set; }
    public string? Warning { get; set; }
}

public class SourceCounts
{
    public string TableName { get; set; } = string.Empty;
    public int Count { get; set; }
}

public class MedicalConditionDuplicateRow
{
    public string NormalizedName { get; set; } = string.Empty;
    public string KeeperId { get; set; } = string.Empty;
    public string KeeperName { get; set; } = string.Empty;
    public string DuplicateId { get; set; } = string.Empty;
    public string DuplicateName { get; set; } = string.Empty;
    public int AffectedLinks { get; set; }
}

public class MedicalConditionRepairPreview
{
    public string TenantId { get; set; } = string.Empty;
    public int DuplicateConditionRows { get; set; }
    public int DuplicateNameGroups { get; set; }
    public int PatientConditionLinksToRepoint { get; set; }
    public List<MedicalConditionDuplicateRow> TopRows { get; set; } = new();
}

public class MedicalConditionRepairResult
{
    public string TenantId { get; set; } = string.Empty;
    public int RepointedPatientConditionLinks { get; set; }
    public int SoftDeletedDuplicateConditions { get; set; }
    public int DuplicateRowsDetected { get; set; }
}

public class DentalServiceDuplicateRow
{
    public string NormalizedName { get; set; } = string.Empty;
    public string KeeperId { get; set; } = string.Empty;
    public string KeeperName { get; set; } = string.Empty;
    public string DuplicateId { get; set; } = string.Empty;
    public string DuplicateName { get; set; } = string.Empty;
    public int AffectedPrescriptionLinks { get; set; }
    public int AffectedTreatmentLinks { get; set; }
}

public class DentalServiceRepairPreview
{
    public string TenantId { get; set; } = string.Empty;
    public int DuplicateServiceRows { get; set; }
    public int DuplicateNameGroups { get; set; }
    public int PrescriptionLinksToRepoint { get; set; }
    public int TreatmentLinksToRepoint { get; set; }
    public List<DentalServiceDuplicateRow> TopRows { get; set; } = new();
}

public class DentalServiceRepairResult
{
    public string TenantId { get; set; } = string.Empty;
    public int DuplicateRowsDetected { get; set; }
    public int RepointedPrescriptionServiceLinks { get; set; }
    public int RepointedTreatmentServiceLinks { get; set; }
    public int SoftDeletedDuplicateServices { get; set; }
}
