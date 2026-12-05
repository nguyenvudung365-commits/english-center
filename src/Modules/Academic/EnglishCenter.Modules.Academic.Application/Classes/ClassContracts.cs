using System.ComponentModel.DataAnnotations;

namespace EnglishCenter.Modules.Academic.Application.Classes;

// Kiểu nullable để thiếu trường trả 400 thay vì nhận giá trị mặc định (0, Guid.Empty, 0001-01-01).
public sealed record CreateClassRequest(
    [Required, MaxLength(50)] string Code,
    [Required, MaxLength(200)] string Name,
    [Required] Guid? CourseId,
    [Required] string ClassType,
    [Required] DateOnly? StartDate,
    [Required] DateOnly? EndDate,
    [Required] int? MaxStudents,
    [Required] decimal? TuitionFee,
    [Required] Guid? TeacherId);

public sealed record ClassResponse(Guid Id, string Code, string Name, Guid CourseId, string CourseCode, string CourseName,
    string ClassType, DateOnly StartDate, DateOnly EndDate, int MaxStudents, decimal TuitionFee, Guid TeacherId,
    string TeacherName, string Status, DateTimeOffset CreatedAt);

public sealed record CourseResponse(Guid Id, string Code, string Name, string? Description, bool IsRetired = false);
public sealed record WriteCourseRequest([Required, MaxLength(50)] string Code, [Required, MaxLength(200)] string Name,
    [MaxLength(2000)] string? Description);
public sealed record RetireCourseRequest([Required] bool? IsRetired);

public sealed record TeacherResponse(Guid Id, string FullName, string Email);

// Số sự kiện đã phát; không xác nhận mọi handler nhận đã lưu thành công.
public sealed record RepublishClassesResponse(int Published);

public sealed record ClassListQuery
{
    public string? Search { get; init; }
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    public string? Status { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 20;
}

public sealed record ClassPageResponse(IReadOnlyList<ClassResponse> Items, int Page, int PageSize, int Total, DateOnly AsOfDate);
