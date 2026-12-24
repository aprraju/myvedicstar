using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Integration;
using MyVedicStar.Kundali.Shared;
using MyVedicStar.Shared.Exceptions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>KUN-23: what happens to a profile's Kundali data when the profile module deletes the profile.</summary>
public sealed class KundaliProfileDeletionTests
{
    private static readonly CancellationToken Token = CancellationToken.None;
    private readonly Guid accountId = Guid.NewGuid();
    private readonly Guid profileId = Guid.NewGuid();
    private readonly IKundaliRepository repository = Substitute.For<IKundaliRepository>();
    private readonly IKundaliReportStore reports = Substitute.For<IKundaliReportStore>();
    private readonly IKundaliReportDocumentStore documents = Substitute.For<IKundaliReportDocumentStore>();

    private KundaliProfileDeletionParticipant Participant() =>
        new(new KundaliProfileDeletion(repository, reports, documents));

    private KundaliReport Report(string? reference) =>
        new(Guid.NewGuid(), profileId, KundaliReportVariants.Short, [KundaliSections.Overview],
            reference is null ? KundaliReportStatus.Failed : KundaliReportStatus.Ready, 3, DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch, reference, null, []);

    [Fact]
    public async Task Documents_go_first_then_their_records_then_the_rows()
    {
        reports.ListAsync(accountId, profileId, Token).Returns([Report("a.pdf"), Report(null), Report("b.pdf")]);

        await Participant().RemoveAsync(accountId, profileId, Token);

        Received.InOrder(() =>
        {
            reports.ListAsync(accountId, profileId, Token);
            documents.DeleteAsync("a.pdf", Token);
            documents.DeleteAsync("b.pdf", Token);
            reports.DeleteForProfileAsync(accountId, profileId, Token);
            repository.DeleteForProfileAsync(accountId, profileId, Token);
        });
    }

    [Fact]
    public async Task A_document_that_cannot_be_removed_fails_the_deletion_and_keeps_its_record()
    {
        reports.ListAsync(accountId, profileId, Token).Returns([Report("a.pdf")]);
        documents.DeleteAsync("a.pdf", Token).ThrowsAsync(new IntegrationException("Storage is unavailable.", "test"));

        await Assert.ThrowsAsync<IntegrationException>(() => Participant().RemoveAsync(accountId, profileId, Token));

        // The record is the only thing that says where the document is, so that a retry can find it.
        await reports.DidNotReceiveWithAnyArgs().DeleteForProfileAsync(default, default, default);
        await repository.DidNotReceiveWithAnyArgs().DeleteForProfileAsync(default, default, default);
    }
}
