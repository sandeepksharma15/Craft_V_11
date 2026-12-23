using System.Text;
using System.Text.Json;
using Craft.Core.Abstractions;
using Craft.Data;
using Craft.Domain.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Outbox;

public static class OutboxExtensions
{
    extension(CraftDataBuilder builder)
    {
        public CraftDataBuilder UseOutbox()
            => builder.AddFeature(_ => new OutboxFeature());

        public CraftDataBuilder UseTenantOutbox<TKey>() where TKey : notnull
            => builder.AddFeature(services => OutboxFeature.ForTenant(services.GetRequiredService<ICurrentTenant<TKey>>()));

        public CraftDataBuilder UseTenantOutbox()
            => builder.UseTenantOutbox<KeyType>();
    }

    extension(DbContext context)
    {
        /// <summary>Stage an event in the same unit of work. SaveChanges commits it alongside business data.</summary>
        public void EnqueueOutbox(IDomainEvent domainEvent)
            => context.EnqueueOutbox(domainEvent, DateTimeOffset.UnixEpoch);

        /// <summary>Stage an event that becomes eligible for delivery no earlier than the supplied instant.</summary>
        public void EnqueueOutbox(IDomainEvent domainEvent, DateTimeOffset notBefore)
        {
            ArgumentNullException.ThrowIfNull(domainEvent);
            string partition = OutboxFeature.Require(context).Partition;
            Guid id = domainEvent.EventId;
            string type = domainEvent.EventType;
            DateTime occurred = domainEvent.OccurredOnUtc;

            if (id == Guid.Empty || occurred.Kind != DateTimeKind.Utc || type is not { Length: > 0 and <= 128 }
                || type.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not ('.' or '-' or '_' or ':')))
                throw new ArgumentException("Outbox events require a non-empty ID, UTC timestamp and stable ASCII event name.", nameof(domainEvent));

            string payload = JsonSerializer.Serialize(domainEvent, domainEvent.GetType());
            if (Encoding.UTF8.GetByteCount(payload) > 64 * 1024)
                throw new ArgumentException("Outbox event payloads cannot exceed 64 KiB.", nameof(domainEvent));

            context.Add(new OutboxRecord
            {
                EventId = id,
                EventType = type,
                OccurredOnUtc = occurred,
                Payload = payload,
                Partition = partition,
                AvailableOnUtc = notBefore.UtcDateTime
            });
        }
    }
}
