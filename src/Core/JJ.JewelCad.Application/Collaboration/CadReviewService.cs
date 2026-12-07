using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Domain;
namespace JJ.JewelCad.Application.Collaboration;

public enum CadReviewRole { Designer,Reviewer,Viewer }
public enum CadReviewNoteStatus { Open,Resolved,Reopened,Rejected,Archived }
public enum CadProposalStatus { Pending,ApprovedForLocalReview,Rejected }
public sealed record CadReviewDocumentAccess(string Revision,IReadOnlyCollection<Guid> ObjectIds,bool CanOwnReview);
/// <summary>Trusted server adapter MUST authorize subject/document against current ACL and resolve current authoritative references.</summary>
public interface ICadReviewDocumentAuthority
{
    public Task<CadReviewDocumentAccess> ReadAuthorizedAsync(string subject,string documentId,CancellationToken token);
}
public sealed record CadReviewNote(Guid Id,Guid ObjectId,string Author,DateTimeOffset CreatedUtc,string Text,CadReviewNoteStatus Status);
public sealed record CadReviewProposal(Guid Id,Guid ObjectId,string Author,string BaselineRevision,string Parameter,double Previous,double Proposed,CadProposalStatus Status);
public sealed record CadReviewSnapshot(Guid SessionId,string DocumentId,string Owner,int Version,bool Ended,KeyValuePair<string,CadReviewRole>[] Participants,CadReviewNote[] Notes,CadReviewProposal[] Proposals);

/// <summary>Bounded single-process review service core. NOT a deployed collaboration server, transport, durable store or geometry synchronizer.</summary>
public sealed class CadReviewService
{
    private sealed class Session
    {
        internal Guid Id;internal string Document="",Owner="";internal int Version=1;internal bool Ended;
        internal readonly Dictionary<string,CadReviewRole> Participants=new(StringComparer.Ordinal);
        internal readonly Dictionary<Guid,CadReviewNote> Notes=new();internal readonly Dictionary<Guid,CadReviewProposal> Proposals=new();
        internal readonly HashSet<Guid> Commands=new();
    }
    private readonly IUserIdentityService _identity;private readonly ICadReviewDocumentAuthority _authority;
    private readonly object _gate=new();private readonly Dictionary<Guid,Session> _sessions=new();
    public CadReviewService(IUserIdentityService identity,ICadReviewDocumentAuthority authority)
    {_identity=identity??throw new ArgumentNullException(nameof(identity));_authority=authority??throw new ArgumentNullException(nameof(authority));}
    private static void Text(string value,int length)
    {if((value is null || string.IsNullOrWhiteSpace(value))||value.Length>length||value.Any(c=>char.IsControl(c)&&c!='\n'))throw new DomainValidationException("Bounded review text required.");}
    private async Task<(string Actor,CadReviewDocumentAccess Access)> Authorize(string document,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();var user=await _identity.GetCurrentAsync(token).ConfigureAwait(false);
        if(user is null||!user.EmailVerified)throw new UnauthorizedAccessException("Verified authenticated identity required.");
        var access=await _authority.ReadAuthorizedAsync(user.Subject,document,token).ConfigureAwait(false)??throw new UnauthorizedAccessException("Document access denied.");
        Text(access.Revision,256);if(access.ObjectIds is null||access.ObjectIds.Count>2000||access.ObjectIds.Any(id=>id==Guid.Empty))throw new DomainValidationException("Authoritative object scope invalid/oversized.");
        token.ThrowIfCancellationRequested();return(user.Subject,access with{ObjectIds=access.ObjectIds.ToArray()});
    }
    private string Document(Guid id){lock(_gate)return _sessions.TryGetValue(id,out var s)?s.Document:throw new UnauthorizedAccessException("Session unavailable.");}
    private Session Read(Guid id,string actor)
    {
        if(!_sessions.TryGetValue(id,out var s)||s.Ended||s.Owner!=actor&&!s.Participants.ContainsKey(actor))throw new UnauthorizedAccessException("Session unavailable or access revoked.");return s;
    }
    private static void Owner(Session s,string actor,bool canOwn){if(s.Owner!=actor||!canOwn)throw new UnauthorizedAccessException("Session owner permission required.");}
    private static void Write(Session s,int expected,Guid command)
    {
        if(s.Version!=expected)throw new DomainValidationException("Session version conflict; fetch current review before retry.");
        if(command==Guid.Empty||s.Commands.Contains(command)||s.Commands.Count>=4096)throw new DomainValidationException("Duplicate/invalid command or session event budget exceeded.");
    }
    private static void CurrentOwnerWrite(Session s,string actor,bool canOwn)
    {if(s.Owner==actor&&!canOwn)throw new UnauthorizedAccessException("Current document owner/editor privilege revoked.");}
    private static void Commit(Session s,Guid command){s.Commands.Add(command);s.Version++;}
    private static CadReviewSnapshot Snapshot(Session s)=>new(s.Id,s.Document,s.Owner,s.Version,s.Ended,s.Participants.ToArray(),s.Notes.Values.ToArray(),s.Proposals.Values.ToArray());
    public async Task<CadReviewSnapshot> CreateAsync(string document,CancellationToken token=default)
    {
        Text(document,100);var auth=await Authorize(document,token).ConfigureAwait(false);if(!auth.Access.CanOwnReview)throw new UnauthorizedAccessException("Document owner/editor authorization required to create review.");
        lock(_gate){if(_sessions.Count>=32)throw new DomainValidationException("Review session budget reached; no silent eviction.");var s=new Session{Id=Guid.NewGuid(),Document=document,Owner=auth.Actor};_sessions.Add(s.Id,s);return Snapshot(s);}
    }
    public async Task<CadReviewSnapshot> GetAsync(Guid session,CancellationToken token=default)
    {var auth=await Authorize(Document(session),token).ConfigureAwait(false);lock(_gate)return Snapshot(Read(session,auth.Actor));}
    public async Task<CadReviewSnapshot> SetParticipantAsync(Guid session,int version,Guid command,string participant,CadReviewRole? role,CancellationToken token=default)
    {
        Text(participant,200);if(role.HasValue&&!Enum.IsDefined(typeof(CadReviewRole),role.Value))throw new DomainValidationException("Invalid review role.");
        var auth=await Authorize(Document(session),token).ConfigureAwait(false);
        lock(_gate)
        {
            var s=Read(session,auth.Actor);Owner(s,auth.Actor,auth.Access.CanOwnReview);token.ThrowIfCancellationRequested();CurrentOwnerWrite(s,auth.Actor,auth.Access.CanOwnReview);Write(s,version,command);
            if(participant==s.Owner)throw new DomainValidationException("Owner cannot be removed or downgraded through participant API.");
            if(role.HasValue){if(!s.Participants.ContainsKey(participant)&&s.Participants.Count>=64)throw new DomainValidationException("Participant budget exceeded.");s.Participants[participant]=role.Value;}else s.Participants.Remove(participant);
            // Revocation/downgrade invalidates outstanding proposal approvals; no permission survives by cached proposal data.
            if(role!=CadReviewRole.Designer)
                foreach(var id in s.Proposals.Values.Where(p=>p.Author==participant&&(p.Status is CadProposalStatus.Pending or CadProposalStatus.ApprovedForLocalReview)).Select(p=>p.Id).ToArray())
                    s.Proposals[id]=s.Proposals[id] with{Status=CadProposalStatus.Rejected};
            Commit(s,command);return Snapshot(s);
        }
    }
    public async Task<CadReviewSnapshot> AddNoteAsync(Guid session,int version,Guid command,Guid objectId,string text,CancellationToken token=default)
    {
        Text(text,2000);var auth=await Authorize(Document(session),token).ConfigureAwait(false);
        lock(_gate)
        {
            var s=Read(session,auth.Actor);token.ThrowIfCancellationRequested();CurrentOwnerWrite(s,auth.Actor,auth.Access.CanOwnReview);Write(s,version,command);if(s.Owner!=auth.Actor&&s.Participants[auth.Actor]==CadReviewRole.Viewer)throw new UnauthorizedAccessException("Viewer cannot annotate.");
            if(!auth.Access.ObjectIds.Contains(objectId))throw new DomainValidationException("Annotation target unavailable in authorized document.");if(s.Notes.Count>=256)throw new DomainValidationException("Annotation budget exceeded.");
            var note=new CadReviewNote(Guid.NewGuid(),objectId,auth.Actor,DateTimeOffset.UtcNow,text,CadReviewNoteStatus.Open);s.Notes.Add(note.Id,note);Commit(s,command);return Snapshot(s);
        }
    }
    public async Task<CadReviewSnapshot> SetNoteStatusAsync(Guid session,int version,Guid command,Guid noteId,CadReviewNoteStatus status,CancellationToken token=default)
    {
        if(!Enum.IsDefined(typeof(CadReviewNoteStatus),status))throw new DomainValidationException("Invalid note status.");var auth=await Authorize(Document(session),token).ConfigureAwait(false);
        lock(_gate)
        {
            var s=Read(session,auth.Actor);token.ThrowIfCancellationRequested();CurrentOwnerWrite(s,auth.Actor,auth.Access.CanOwnReview);Write(s,version,command);if(!s.Notes.TryGetValue(noteId,out var note))throw new DomainValidationException("Note unavailable.");
            if(s.Owner!=auth.Actor&&(note.Author!=auth.Actor||s.Participants[auth.Actor]==CadReviewRole.Viewer))throw new UnauthorizedAccessException("Only owner or currently authorized non-viewer author may change status.");
            var allowed=note.Status==CadReviewNoteStatus.Open||note.Status==CadReviewNoteStatus.Reopened?status is CadReviewNoteStatus.Resolved or CadReviewNoteStatus.Rejected or CadReviewNoteStatus.Archived:note.Status is CadReviewNoteStatus.Resolved or CadReviewNoteStatus.Rejected?status is CadReviewNoteStatus.Reopened or CadReviewNoteStatus.Archived:false;
            if(!allowed)throw new DomainValidationException("Unsupported status transition; archived notes are immutable.");
            s.Notes[noteId]=note with{Status=status};Commit(s,command);return Snapshot(s);
        }
    }
    public async Task<CadReviewSnapshot> SubmitNumericProposalAsync(Guid session,int version,Guid command,Guid objectId,string revision,string parameter,double previous,double proposed,CancellationToken token=default)
    {
        Text(revision,256);Text(parameter,100);if(double.IsNaN(previous)||double.IsInfinity(previous)||double.IsNaN(proposed)||double.IsInfinity(proposed)||previous==proposed)throw new DomainValidationException("Changed finite explicit numeric values required.");
        var auth=await Authorize(Document(session),token).ConfigureAwait(false);
        lock(_gate)
        {
            var s=Read(session,auth.Actor);token.ThrowIfCancellationRequested();CurrentOwnerWrite(s,auth.Actor,auth.Access.CanOwnReview);Write(s,version,command);if(s.Owner!=auth.Actor&&s.Participants[auth.Actor]!=CadReviewRole.Designer)throw new UnauthorizedAccessException("Designer permission required for change proposals.");
            if(auth.Access.Revision!=revision||!auth.Access.ObjectIds.Contains(objectId))throw new DomainValidationException("Stale/deleted target; request fresh submission, never overwrite geometry.");
            if(s.Proposals.Count>=128)throw new DomainValidationException("Proposal budget exceeded.");
            if(s.Proposals.Values.Any(p=>(p.Status is CadProposalStatus.Pending or CadProposalStatus.ApprovedForLocalReview)&&p.ObjectId==objectId))throw new DomainValidationException("Overlapping active object proposal; explicit resolution required.");
            var p=new CadReviewProposal(Guid.NewGuid(),objectId,auth.Actor,revision,parameter,previous,proposed,CadProposalStatus.Pending);s.Proposals.Add(p.Id,p);Commit(s,command);return Snapshot(s);
        }
    }
    public async Task<CadReviewSnapshot> DecideProposalAsync(Guid session,int version,Guid command,Guid proposalId,bool approve,CancellationToken token=default)
    {
        var auth=await Authorize(Document(session),token).ConfigureAwait(false);
        lock(_gate)
        {
            var s=Read(session,auth.Actor);Owner(s,auth.Actor,auth.Access.CanOwnReview);token.ThrowIfCancellationRequested();CurrentOwnerWrite(s,auth.Actor,auth.Access.CanOwnReview);Write(s,version,command);
            if(!s.Proposals.TryGetValue(proposalId,out var p)||p.Status!=CadProposalStatus.Pending)throw new DomainValidationException("Pending proposal required; duplicate decisions refused.");
            if(approve&&(auth.Access.Revision!=p.BaselineRevision||!auth.Access.ObjectIds.Contains(p.ObjectId)))throw new DomainValidationException("Revision/target conflict; reject or request fresh submission.");
            // Approval is review DATA only. It never grants Rhino execution authority or proves the claimed previous value.
            s.Proposals[proposalId]=p with{Status=approve?CadProposalStatus.ApprovedForLocalReview:CadProposalStatus.Rejected};Commit(s,command);return Snapshot(s);
        }
    }
    public async Task<CadReviewSnapshot> EndAsync(Guid session,int version,Guid command,CancellationToken token=default)
    {
        var auth=await Authorize(Document(session),token).ConfigureAwait(false);lock(_gate){var s=Read(session,auth.Actor);Owner(s,auth.Actor,auth.Access.CanOwnReview);token.ThrowIfCancellationRequested();CurrentOwnerWrite(s,auth.Actor,auth.Access.CanOwnReview);Write(s,version,command);s.Ended=true;Commit(s,command);return Snapshot(s);}
    }
}
