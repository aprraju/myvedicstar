using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Integration;
using MyVedicStar.Shared.Exceptions;
using NSubstitute;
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

    private string Folder => $"kundali-reports/{accountId:N}/{profileId:N}/";

    [Fact]
    public async Task Records_go_first_then_all_documents_then_the_rows()
    {
        await Participant().RemoveAsync(accountId, profileId, Token);

        Received.InOrder(() =>
        {
            reports.DeleteForProfileAsync(accountId, profileId, Token);
            documents.DeleteFolderAsync(Folder, Token);
            repository.DeleteForProfileAsync(accountId, profileId, Token);
        });
    }

    [Fact]
    public async Task Documents_that_cannot_be_removed_fail_the_deletion_and_a_repeat_finds_them()
    {
        documents.DeleteFolderAsync(Folder, Token).Returns(
            Task.FromException(new IntegrationException("Storage is unavailable.", "test")), Task.CompletedTask);

        await Assert.ThrowsAsync<IntegrationException>(() => Participant().RemoveAsync(accountId, profileId, Token));
        await repository.DidNotReceiveWithAnyArgs().DeleteForProfileAsync(default, default, default);

        // The records are gone by now; the folder does not need them.
        await Participant().RemoveAsync(accountId, profileId, Token);
        await documents.Received(2).DeleteFolderAsync(Folder, Token);
        await repository.Received(1).DeleteForProfileAsync(accountId, profileId, Token);
    }
}
