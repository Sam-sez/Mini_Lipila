-- Run only after confirming with Lipila that these two payouts never left. This refunds the wallet.
BEGIN;

WITH changed_payments AS (
    UPDATE "Payments"
    SET "Status" = 'failed'::payment_status,
        "UpdatedAt" = now()
    WHERE "Id" IN (
        '01a22bc0-c043-7ef7-b45e-6ea324a4db35',
        '01a22bc4-79a4-7f5c-ace9-e371e3fc02c9'
    )
      AND "Status" = 'pending'::payment_status
      AND "Type" = 'disbursement'::payment_type
    RETURNING "WalletId", "Amount"
)
UPDATE "Wallets" AS wallet
SET "Balance" = wallet."Balance" + changed."Amount"
FROM changed_payments AS changed
WHERE wallet."Id" = changed."WalletId";

COMMIT;
