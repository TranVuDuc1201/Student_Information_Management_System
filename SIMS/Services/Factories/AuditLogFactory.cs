using System;
using SIMS.Models.Entities;

namespace SIMS.Services.Factories
{
    public static class AuditLogFactory
    {
        public static AuditLog CreateInfo(
            string action,
            string performedBy,
            string role,
            string targetEntity,
            Guid? actorUserId = null,
            Guid? targetUserId = null)
            => Create(action, performedBy, role, targetEntity, "Info", actorUserId, targetUserId);

        public static AuditLog CreateWarning(
            string action,
            string performedBy,
            string role,
            string targetEntity,
            Guid? actorUserId = null,
            Guid? targetUserId = null)
            => Create(action, performedBy, role, targetEntity, "Warning", actorUserId, targetUserId);

        public static AuditLog CreateCritical(
            string action,
            string performedBy,
            string role,
            string targetEntity,
            Guid? actorUserId = null,
            Guid? targetUserId = null)
            => Create(action, performedBy, role, targetEntity, "Critical", actorUserId, targetUserId);

        public static AuditLog Create(
            string action,
            string performedBy,
            string role,
            string targetEntity,
            string severity,
            Guid? actorUserId = null,
            Guid? targetUserId = null)
        {
            var actor = string.IsNullOrWhiteSpace(performedBy) ? "System" : performedBy.Trim();
            if (actor.Length > 100) actor = actor[..100];

            var target = string.IsNullOrWhiteSpace(targetEntity) ? "System" : targetEntity.Trim();
            if (target.Length > 100) target = target[..100];

            var cleanAction = string.IsNullOrWhiteSpace(action) ? "System Action" : action.Trim();
            if (cleanAction.Length > 100) cleanAction = cleanAction[..100];

            return new AuditLog
            {
                Id = Guid.NewGuid(),
                Action = cleanAction,
                PerformedBy = actor,
                Role = string.IsNullOrWhiteSpace(role) ? "System" : role.Trim(),
                TargetEntity = target,
                Timestamp = DateTime.UtcNow,
                Severity = string.IsNullOrWhiteSpace(severity) ? "Info" : severity.Trim(),
                ActorUserId = actorUserId,
                TargetUserId = targetUserId
            };
        }
    }
}
