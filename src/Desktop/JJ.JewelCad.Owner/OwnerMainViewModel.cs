using System.Security.Cryptography;
using System.Text;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Licensing;
using JJ.JewelCad.Presentation;
using Microsoft.Extensions.Logging;

namespace JJ.JewelCad.Owner;

public sealed class OwnerMainViewModel : ObservableObject
{
    private readonly IOwnerLicensingService _licensing;
    private readonly IUserIdentityService _identity;
    private readonly IUserSessionService _sessions;
    private readonly ILogger<OwnerMainViewModel> _logger;
    private string _entitlementId = string.Empty;
    private string _reason = string.Empty;
    private string _email = string.Empty;
    private string _status = "Owner sign-in required before privileged actions";
    private string _identityStatus = "Checking owner session…";
    private bool _isSignedIn;
    private CancellationTokenSource? _signInCancellation;

    public OwnerMainViewModel(IOwnerLicensingService licensing, IUserIdentityService identity, IUserSessionService sessions, ILogger<OwnerMainViewModel> logger)
    {
        _licensing = licensing;
        _identity = identity;
        _sessions = sessions;
        _logger = logger;
        RevokeCommand = new AsyncRelayCommand(token => PerformAsync(revoke: true, token), CanSubmit);
        RevokeCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception);
        SuspendCommand = new AsyncRelayCommand(token => PerformAsync(revoke: false, token), CanSubmit);
        SuspendCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception);
        SignOutCommand = new AsyncRelayCommand(SignOutAsync);
        SignOutCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception);
        RefreshIdentityCommand = new AsyncRelayCommand(RefreshIdentityAsync);
        RefreshIdentityCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception);
    }

    public string EntitlementId
    {
        get => _entitlementId;
        set
        {
            if (SetProperty(ref _entitlementId, value)) RaiseActionCanExecuteChanged();
        }
    }
    public string Reason
    {
        get => _reason;
        set
        {
            if (SetProperty(ref _reason, value)) RaiseActionCanExecuteChanged();
        }
    }
    public string Email { get => _email; set => SetProperty(ref _email, value); }
    public string Status { get => _status; private set => SetProperty(ref _status, value); }
    public string IdentityStatus { get => _identityStatus; private set => SetProperty(ref _identityStatus, value); }
    public bool IsSignedIn
    {
        get => _isSignedIn;
        private set
        {
            if (SetProperty(ref _isSignedIn, value)) RaiseActionCanExecuteChanged();
        }
    }
    public AsyncRelayCommand RevokeCommand { get; }
    public AsyncRelayCommand SuspendCommand { get; }
    public AsyncRelayCommand SignOutCommand { get; }
    public AsyncRelayCommand RefreshIdentityCommand { get; }

    public async Task InitializeAsync(CancellationToken cancellationToken) => await RefreshIdentityAsync(cancellationToken).ConfigureAwait(true);

    public async Task SignInAsync(string email, string password, CancellationToken cancellationToken)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var previous = Interlocked.Exchange(ref _signInCancellation, source);
        previous?.Cancel();
        previous?.Dispose();
        try
        {
            Status = "Signing in…";
            var identity = await _sessions.SignInAsync(email, password, source.Token).ConfigureAwait(true);
            Email = identity.Email;
            IsSignedIn = true;
            IdentityStatus = $"Session: {identity.Email} (server validates owner role)";
            Status = "Signed in; privileged operations remain server-authorized";
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested)
        {
            Status = "Sign-in canceled";
        }
        catch (Exception exception)
        {
            ReportFailure(exception);
        }
        finally
        {
            Interlocked.CompareExchange(ref _signInCancellation, null, source);
            source.Dispose();
        }
    }

    public void CancelPendingOperations()
    {
        Interlocked.Exchange(ref _signInCancellation, null)?.Cancel();
        RevokeCommand.Cancel();
        SuspendCommand.Cancel();
        SignOutCommand.Cancel();
        RefreshIdentityCommand.Cancel();
    }

    private async Task RefreshIdentityAsync(CancellationToken cancellationToken)
    {
        var user = await _identity.GetCurrentAsync(cancellationToken).ConfigureAwait(true);
        IsSignedIn = user is not null;
        Email = user?.Email ?? string.Empty;
        IdentityStatus = user is null ? "Signed out; authenticate with an owner account" : $"Session: {user.Email} (server validates owner role)";
    }

    private async Task SignOutAsync(CancellationToken cancellationToken)
    {
        await _sessions.SignOutAsync(cancellationToken).ConfigureAwait(true);
        IsSignedIn = false;
        Email = string.Empty;
        IdentityStatus = "Signed out; authenticate with an owner account";
        Status = "Signed out; local authentication tokens were cleared";
    }

    private bool CanSubmit() => IsSignedIn &&
        !string.IsNullOrWhiteSpace(EntitlementId) && EntitlementId.Length <= 160 &&
        !string.IsNullOrWhiteSpace(Reason) && Reason.Trim().Length <= 1000;

    private async Task PerformAsync(bool revoke, CancellationToken cancellationToken)
    {
        var user = await _identity.GetCurrentAsync(cancellationToken).ConfigureAwait(true);
        if (user is null)
        {
            IsSignedIn = false;
            IdentityStatus = "Signed out; sign in with an owner account";
            throw new UnauthorizedAccessException("Owner authentication is required.");
        }

        var entitlementId = EntitlementId.Trim();
        var reason = Reason.Trim();
        var action = revoke ? "revoke" : "suspend";
        var idempotencyKey = CreateIdempotencyKey(action, entitlementId, reason);
        Status = revoke ? "Submitting revocation request…" : "Submitting suspension request…";
        var result = revoke
            ? await _licensing.RevokeAsync(entitlementId, reason, idempotencyKey, cancellationToken).ConfigureAwait(true)
            : await _licensing.SuspendAsync(entitlementId, reason, idempotencyKey, cancellationToken).ConfigureAwait(true);
        Status = result.Accepted
            ? $"Request accepted by trusted server. Audit ID: {result.AuditId ?? "pending"}"
            : $"Server rejected request ({result.ErrorCode ?? "unknown"}).";
    }

    private static string CreateIdempotencyKey(string action, string entitlementId, string reason)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"JJ-JEWEL-OWNER|{action}|{entitlementId}|{reason}"));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    private void RaiseActionCanExecuteChanged()
    {
        RevokeCommand.RaiseCanExecuteChanged();
        SuspendCommand.RaiseCanExecuteChanged();
    }

    private void ReportFailure(Exception exception)
    {
        _logger.LogError(exception, "Owner licensing action failed");
        Status = "Action failed; check redacted diagnostics and server authorization.";
    }
}
