// DataAccess/Entities/Api/ApiH1BSponsor.cs
// Maps to api.h1b_sponsors table.
// Created from USCIS H-1B Employer Data Hub (FY2026 disclosure data).
// 33,585 unique verified H1B-sponsoring employers.
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CareerPanda.DataAccess.Entities.Api;

[Table("h1b_sponsors", Schema = "api")]
public class ApiH1BSponsor
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    /// <summary>Employer name as provided in USCIS data (Title Case).</summary>
    [Column("employer_name")]
    public string EmployerName { get; set; } = string.Empty;

    /// <summary>
    /// UPPERCASE normalized name — used for cross-reference matching against
    /// api.raw_jobs.company_name and api.companies.company_name.
    /// Example: "AMAZON COM SERVICES LLC"
    /// </summary>
    [Column("employer_name_key")]
    public string EmployerNameKey { get; set; } = string.Empty;

    /// <summary>NAICS code prefix, e.g. "54", "31-33".</summary>
    [Column("naics_code")]
    public string? NaicsCode { get; set; }

    /// <summary>Full NAICS description, e.g. "54 - Professional, Scientific, and Technical Services".</summary>
    [Column("industry")]
    public string? Industry { get; set; }

    [Column("city")]
    public string? City { get; set; }

    [Column("state")]
    public string? State { get; set; }

    [Column("zip_code")]
    public string? ZipCode { get; set; }

    /// <summary>Total H1B petitions approved by USCIS for this employer.</summary>
    [Column("total_approvals")]
    public int TotalApprovals { get; set; }

    /// <summary>Total H1B petitions denied by USCIS for this employer.</summary>
    [Column("total_denials")]
    public int TotalDenials { get; set; }

    /// <summary>Approvals + Denials.</summary>
    [Column("total_petitions")]
    public int TotalPetitions { get; set; }

    /// <summary>Fiscal year of the USCIS disclosure data.</summary>
    [Column("fiscal_year")]
    public string FiscalYear { get; set; } = "2026";

    [Column("created_on")]
    public DateTime CreatedOn { get; set; } = DateTime.UtcNow;

    [Column("updated_on")]
    public DateTime UpdatedOn { get; set; } = DateTime.UtcNow;
}
