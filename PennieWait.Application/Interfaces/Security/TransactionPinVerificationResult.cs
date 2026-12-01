namespace PennieWait.Application.Interfaces.Security;

public enum TransactionPinVerificationResult
{
    Verified,
    Invalid,
    Locked,
    LockedNow,
    InvalidFinalWarning 
}
