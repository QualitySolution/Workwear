using System;
using QS.Permissions;
using QSProjectsLib;

namespace Workwear.Tools.Permissions {
	public class PermissionsService: ICurrentPermissionService {
		private readonly BaseParameters baseParameters;

		public PermissionsService(BaseParameters baseParameters) {
			this.baseParameters = baseParameters ?? throw new ArgumentNullException(nameof(baseParameters));
		}

		public IPermissionResult ValidateEntityPermission(Type entityType, DateTime? documentDate = null) {
			var canEditByDate = !documentDate.HasValue || documentDate.Value >= (baseParameters.EditLockDate?.AddDays(1) ?? DateTime.MinValue);
			var canDelete = QSMain.User.Permissions["can_delete"];
			return new EntityPermissionResult {
				CanCreate = true,
				CanRead = true,
				CanUpdate = canEditByDate,
				CanDelete = canDelete && canEditByDate,
				UpdateDenialReason = canEditByDate ? null : "В закрытом периоде",
				DeleteDenialReason = !canEditByDate ? "В закрытом периоде" : canDelete ? null : "У вас нет права на удаление"
			};
		}

		public bool ValidatePresetPermission(string permissionName) {
			return QSMain.User.Permissions[permissionName];
		}

		public class EntityPermissionResult : SimplePermissionResult {
			public string UpdateDenialReason { get; set; }
			public string DeleteDenialReason { get; set; }
		}
	}
}
