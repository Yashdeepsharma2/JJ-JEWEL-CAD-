using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Application.Collaboration;
using JJ.JewelCad.Domain;
using Xunit;
namespace JJ.JewelCad.Application.Tests;
/// <summary>In-process synthetic auth/document fixtures; NOT deployed authorization, network or Rhino evidence.</summary>
public sealed class CadReviewServiceTests
{
    private sealed class Identity:IUserIdentityService
    {
        internal string? Subject="owner";
        public Task<UserIdentity?> GetCurrentAsync(CancellationToken token)=>Task.FromResult(Subject is null?null:new UserIdentity(Subject,Subject+"@example.test",true));
        public Task SignOutAsync(CancellationToken token){Subject=null;return Task.CompletedTask;}
    }
    private sealed class Authority:ICadReviewDocumentAuthority
    {
        internal readonly Guid Object=Guid.NewGuid();internal string Revision="r1";internal bool Allow=true;internal bool Own=true;
        public Task<CadReviewDocumentAccess> ReadAuthorizedAsync(string subject,string doc,CancellationToken token)
        {if(!Allow)throw new UnauthorizedAccessException();return Task.FromResult(new CadReviewDocumentAccess(Revision,new[]{Object},Own&&subject=="owner"));}
    }
    private static (CadReviewService Service,Identity Identity,Authority Authority) Setup(){var i=new Identity();var a=new Authority();return(new(i,a),i,a);}
    [Fact]public async Task UnauthenticatedRefused(){var x=Setup();x.Identity.Subject=null;await Assert.ThrowsAsync<UnauthorizedAccessException>(()=>x.Service.CreateAsync("doc"));}
    [Fact]public async Task DocumentAccessRequired(){var x=Setup();x.Authority.Allow=false;await Assert.ThrowsAsync<UnauthorizedAccessException>(()=>x.Service.CreateAsync("doc"));}
    [Fact]public async Task OwnerCanCreateObjectNote(){var x=Setup();var s=await x.Service.CreateAsync("doc");s=await x.Service.AddNoteAsync(s.SessionId,s.Version,Guid.NewGuid(),x.Authority.Object,"Check seat");Assert.Equal("owner",Assert.Single(s.Notes).Author);}
    [Fact]public async Task MissingTargetRefused(){var x=Setup();var s=await x.Service.CreateAsync("doc");await Assert.ThrowsAsync<DomainValidationException>(()=>x.Service.AddNoteAsync(s.SessionId,s.Version,Guid.NewGuid(),Guid.NewGuid(),"Note"));}
    [Fact]public async Task ViewerCannotAnnotate(){var x=Setup();var s=await x.Service.CreateAsync("doc");s=await x.Service.SetParticipantAsync(s.SessionId,s.Version,Guid.NewGuid(),"viewer",CadReviewRole.Viewer);x.Identity.Subject="viewer";await Assert.ThrowsAsync<UnauthorizedAccessException>(()=>x.Service.AddNoteAsync(s.SessionId,s.Version,Guid.NewGuid(),x.Authority.Object,"Note"));}
    [Fact]public async Task RevocationBlocksRead(){var x=Setup();var s=await x.Service.CreateAsync("doc");s=await x.Service.SetParticipantAsync(s.SessionId,s.Version,Guid.NewGuid(),"reviewer",CadReviewRole.Reviewer);s=await x.Service.SetParticipantAsync(s.SessionId,s.Version,Guid.NewGuid(),"reviewer",null);x.Identity.Subject="reviewer";await Assert.ThrowsAsync<UnauthorizedAccessException>(()=>x.Service.GetAsync(s.SessionId));}
    [Fact]public async Task SessionVersionConflictRejectsOverwrite(){var x=Setup();var s=await x.Service.CreateAsync("doc");await x.Service.AddNoteAsync(s.SessionId,s.Version,Guid.NewGuid(),x.Authority.Object,"First");await Assert.ThrowsAsync<DomainValidationException>(()=>x.Service.AddNoteAsync(s.SessionId,s.Version,Guid.NewGuid(),x.Authority.Object,"Stale"));}
    [Fact]public async Task DuplicateCommandRefused(){var x=Setup();var s=await x.Service.CreateAsync("doc");var command=Guid.NewGuid();s=await x.Service.AddNoteAsync(s.SessionId,s.Version,command,x.Authority.Object,"First");await Assert.ThrowsAsync<DomainValidationException>(()=>x.Service.AddNoteAsync(s.SessionId,s.Version,command,x.Authority.Object,"Duplicate"));}
    [Fact]public async Task OverlappingObjectProposalRefused(){var x=Setup();var s=await x.Service.CreateAsync("doc");s=await x.Service.SubmitNumericProposalAsync(s.SessionId,s.Version,Guid.NewGuid(),x.Authority.Object,"r1","diameter",6,7);await Assert.ThrowsAsync<DomainValidationException>(()=>x.Service.SubmitNumericProposalAsync(s.SessionId,s.Version,Guid.NewGuid(),x.Authority.Object,"r1","diameter",6,8));}
    [Fact]public async Task RevisionConflictPreventsApproval(){var x=Setup();var s=await x.Service.CreateAsync("doc");s=await x.Service.SubmitNumericProposalAsync(s.SessionId,s.Version,Guid.NewGuid(),x.Authority.Object,"r1","diameter",6,7);x.Authority.Revision="r2";await Assert.ThrowsAsync<DomainValidationException>(()=>x.Service.DecideProposalAsync(s.SessionId,s.Version,Guid.NewGuid(),s.Proposals[0].Id,true));}
    [Fact]public async Task ApprovalIsNotGeometryExecution(){var x=Setup();var s=await x.Service.CreateAsync("doc");s=await x.Service.SubmitNumericProposalAsync(s.SessionId,s.Version,Guid.NewGuid(),x.Authority.Object,"r1","diameter",6,7);s=await x.Service.DecideProposalAsync(s.SessionId,s.Version,Guid.NewGuid(),s.Proposals[0].Id,true);Assert.Equal(CadProposalStatus.ApprovedForLocalReview,Assert.Single(s.Proposals).Status);}
    [Fact]public async Task EndedSessionRefusesRead(){var x=Setup();var s=await x.Service.CreateAsync("doc");await x.Service.EndAsync(s.SessionId,s.Version,Guid.NewGuid());await Assert.ThrowsAsync<UnauthorizedAccessException>(()=>x.Service.GetAsync(s.SessionId));}
    [Fact]public async Task RevokedDocumentOwnerPrivilegePreventsApproval(){var x=Setup();var s=await x.Service.CreateAsync("doc");s=await x.Service.SubmitNumericProposalAsync(s.SessionId,s.Version,Guid.NewGuid(),x.Authority.Object,"r1","diameter",6,7);x.Authority.Own=false;await Assert.ThrowsAsync<UnauthorizedAccessException>(()=>x.Service.DecideProposalAsync(s.SessionId,s.Version,Guid.NewGuid(),s.Proposals[0].Id,true));}
}
