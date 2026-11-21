BEGIN TRANSACTION;
GO

CREATE TABLE [OutboxMessages] (
    [MessageId] uniqueidentifier NOT NULL,
    [MessageType] nvarchar(200) NOT NULL,
    [RoutingKey] nvarchar(255) NOT NULL,
    [Payload] nvarchar(max) NOT NULL,
    [CreatedAtUtc] datetimeoffset NOT NULL,
    [PublishedAtUtc] datetimeoffset NULL,
    [Attempts] int NOT NULL,
    [NextAttemptAtUtc] datetimeoffset NULL,
    [LastError] nvarchar(2000) NULL,
    CONSTRAINT [PK_OutboxMessages] PRIMARY KEY ([MessageId]),
    CONSTRAINT [CK_OutboxMessages_Attempts] CHECK ([Attempts] >= 0),
    CONSTRAINT [CK_OutboxMessages_Payload] CHECK (ISJSON([Payload]) = 1)
);
GO

CREATE INDEX [IX_OutboxMessages_NextAttemptAtUtc_CreatedAtUtc] ON [OutboxMessages] ([NextAttemptAtUtc], [CreatedAtUtc]) WHERE [PublishedAtUtc] IS NULL;
GO

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261121222417_AddOutboxMessages', N'8.0.22');
GO

COMMIT;
GO

