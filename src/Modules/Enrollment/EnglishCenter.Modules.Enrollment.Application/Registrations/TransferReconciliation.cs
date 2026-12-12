namespace EnglishCenter.Modules.Enrollment.Application.Registrations;

public sealed record TransferReconciliationResponse(Guid StudentId, Guid InvoiceEnrollmentId, decimal CurrentTuitionFee);

public sealed class TransferReconciliation(IEnrollmentStore store, EnrollmentService enrollments)
{
    public async Task<TransferReconciliationResponse> GetAsync(Guid id, CancellationToken ct)
    {
        await enrollments.EnsureManagerAsync(ct);
        var current = await store.FindAsync(id, ct) ?? throw new EnrollmentFailure(404, "Enrollment not found.");
        var original = current;
        var visited = new HashSet<Guid> { current.Id };

        // A transfer does not create an invoice, so only the first registration owns it.
        while (original.TransferredFromEnrollmentId is { } previousId)
        {
            if (!visited.Add(previousId))
                throw new EnrollmentFailure(409, "Enrollment transfer history is inconsistent.");

            var previous = await store.FindAsync(previousId, ct);
            if (previous is null || previous.StudentId != current.StudentId)
                throw new EnrollmentFailure(409, "Enrollment transfer history is inconsistent.");
            original = previous;
        }

        return new(current.StudentId, original.Id, current.TuitionFee);
    }
}
