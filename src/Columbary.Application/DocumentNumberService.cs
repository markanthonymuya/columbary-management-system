using Columbary.Domain;

namespace Columbary.Application;

public sealed class DocumentNumberService(IDocumentSequenceRepository repository)
{
    public async Task<string> SuggestAsync(DocumentType type, CancellationToken cancellationToken = default) =>
        DocumentNumber.Format(type, await repository.PeekNextAsync(type, cancellationToken));

    public async Task ConfirmPhysicalReceiptAsync(string actualNumber, CancellationToken cancellationToken = default)
    {
        if (!DocumentNumber.TryParse(DocumentType.AcknowledgementReceipt, actualNumber, out var actual))
            throw new InvalidOperationException("The acknowledgment receipt number must use AR# followed by five digits.");
        if (await repository.ExistsAsync(DocumentType.AcknowledgementReceipt, actualNumber, cancellationToken))
            throw new InvalidOperationException($"Receipt {actualNumber} has already been used.");

        var next = await repository.PeekNextAsync(DocumentType.AcknowledgementReceipt, cancellationToken);
        if (actual >= next)
            await repository.ReserveAsync(DocumentType.AcknowledgementReceipt, actual + 1, cancellationToken);
    }
}
