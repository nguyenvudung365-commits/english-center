using EnglishCenter.Modules.Identity.Contracts;

namespace EnglishCenter.Modules.Identity.Application.Authentication;

internal sealed class StudentDisplayDirectory(IIdentityStore store) : IStudentDisplayDirectory
{
    public async Task<IReadOnlyList<StudentDisplay>> FindActiveAsync(IReadOnlyCollection<Guid> studentIds, CancellationToken ct) =>
        (await store.ActiveStudentsAsync(studentIds, ct)).Select(x => new StudentDisplay(x.Id, x.Name, x.Code)).ToArray();
}
