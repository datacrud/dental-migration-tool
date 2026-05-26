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
