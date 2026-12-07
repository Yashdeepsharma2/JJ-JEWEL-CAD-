using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.History;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class NativeUndoReviewTests
{
    private static NativeHistoryContext Context()=>new("doc","revision",10,false,false,false,true);
    [Fact]public void StableIdleContextCanAttemptOnly(){var c=Context();NativeUndoReview.Validate(NativeHistoryAction.UndoLast,c,c);}
    [Fact]public void WrongDocumentRefused(){var c=Context();Assert.Throws<DomainValidationException>(()=>NativeUndoReview.Validate(NativeHistoryAction.UndoLast,c,c with{DocumentId="other"}));}
    [Fact]public void ChangedRevisionRefused(){var c=Context();Assert.Throws<DomainValidationException>(()=>NativeUndoReview.Validate(NativeHistoryAction.RedoLast,c,c with{Revision="new"}));}
    [Fact]public void ChangedUndoSerialRefused(){var c=Context();Assert.Throws<DomainValidationException>(()=>NativeUndoReview.Validate(NativeHistoryAction.UndoLast,c,c with{NextUndoSerial=11}));}
    [Fact]public void RecordingActiveRefused(){var c=Context();Assert.Throws<DomainValidationException>(()=>NativeUndoReview.Validate(NativeHistoryAction.UndoLast,c,c with{RecordingActive=true}));}
    [Fact]public void UndoActiveRefused(){var c=Context();Assert.Throws<DomainValidationException>(()=>NativeUndoReview.Validate(NativeHistoryAction.UndoLast,c,c with{UndoActive=true}));}
    [Fact]public void RecordingDisabledRefused(){var c=Context();Assert.Throws<DomainValidationException>(()=>NativeUndoReview.Validate(NativeHistoryAction.RedoLast,c,c with{RecordingEnabled=false}));}
    [Fact]public void UndefinedActionRefused(){var c=Context();Assert.Throws<DomainValidationException>(()=>NativeUndoReview.Validate((NativeHistoryAction)999,c,c));}
}
