-- Crazy Keyboard test-only subscription activation
-- Target: normalized phone 13800138000
-- Duration: 30 days from execution time
-- Do not run this script in production without changing the PaymentProvider marker.

BEGIN TRANSACTION;

UPDATE Subscriptions
SET
    Status = 'Active',
    StartAt = strftime('%Y-%m-%dT%H:%M:%fZ', 'now'),
    ExpireAt = strftime('%Y-%m-%dT%H:%M:%fZ', 'now', '+30 days'),
    PaymentProvider = 'Test',
    ExternalTransactionId = 'manual-test-13800138000',
    UpdatedAt = strftime('%Y-%m-%dT%H:%M:%fZ', 'now')
WHERE UserId = (
    SELECT Id
    FROM Users
    WHERE NormalizedPhone = '13800138000'
);

SELECT changes() AS UpdatedSubscriptionRows;

SELECT
    u.Username,
    u.Phone,
    u.Email,
    s.Status,
    s.StartAt,
    s.ExpireAt,
    s.PaymentProvider,
    s.UpdatedAt
FROM Users u
LEFT JOIN Subscriptions s ON s.UserId = u.Id
WHERE u.NormalizedPhone = '13800138000';

COMMIT;
