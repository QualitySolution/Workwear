using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using Gamma.Utilities;
using QS.DomainModel.Entity;
using QS.DomainModel.UoW;
using QS.Extensions.Observable.Collections.List;
using QS.HistoryLog;
using Workwear.Domain.ClothingService;
using Workwear.Domain.Operations;
using Workwear.Repository.Operations;

namespace Workwear.Domain.Stock.Documents
{
	[Appellative (Gender = GrammaticalGender.Masculine,
		NominativePlural = "документы возврата",
		Nominative = "документ возврата",
		Genitive = "документа возврата"
		)]
	[HistoryTrace]
	public class Return : StockDocument, IValidatableObject
	{
		private static NLog.Logger logger = NLog.LogManager.GetCurrentClassLogger ();
		#region Свойства
		private Warehouse warehouse;
		[Display(Name = "Склад")]
		[Required(ErrorMessage = "Склад должен быть указан.")]
		public virtual Warehouse Warehouse {
			get => warehouse;
			set { SetField(ref warehouse, value, () => Warehouse); }
		}

		private IObservableList<ReturnItem> items = new ObservableList<ReturnItem>();
		[Display (Name = "Строки документа")]
		public virtual IObservableList<ReturnItem> Items {
			get => items;
			set { SetField (ref items, value, () => Items); }
		}
		#endregion
		public virtual string Title => $"Возврат от работника №{DocNumberText} от {Date:d}";

		#region IValidatableObject implementation
		public virtual IEnumerable<ValidationResult> Validate (ValidationContext validationContext) {
			if (Date < new DateTime(2008, 1, 1))
				yield return new ValidationResult ("Дата должны указана (не ранее 2008-го)",
					new[] { this.GetPropertyName (o => o.Date)});

			if (DocNumber != null && DocNumber.Length > 15)
				yield return new ValidationResult ("Номер документа должен быть не более 15 символов",
					new[] { this.GetPropertyName (o => o.DocNumber)});

			if(Items.Count == 0)
				yield return new ValidationResult ("Документ должен содержать хотя бы одну строку.",
					new[] { this.GetPropertyName (o => o.Items)});

			if(Items.Any (i => i.Amount <= 0))
				yield return new ValidationResult ("Документ не должен содержать строк с нулевым количеством.",
					new[] { this.GetPropertyName (o => o.Items)});

			var duplicateBarcodeTitles = Items
				.SelectMany(i => i.Barcodes)
				.Where(b => b != null)
				.GroupBy(b => b.Id != 0 ? (object)b.Id : b)
				.Where(g => g.Count() > 1)
				.Select(g => g.First().Title)
				.ToList();
			if(duplicateBarcodeTitles.Any())
				yield return new ValidationResult(
					$"В документе несколько раз указана одна и та же метка: {string.Join(", ", duplicateBarcodeTitles)}.",
					new[] { nameof(Items) });

			foreach(var item in items) {
				if(item.ReturnFrom != ReturnFrom.Employee || item.EmployeeCard == null) continue;
				if(item.IssuedEmployeeOnOperation == null ||
				   !DomainHelper.EqualDomainObjects(item.IssuedEmployeeOnOperation.Employee, item.EmployeeCard))
					yield return new ValidationResult(
						$"{item.Nomenclature.Name}: номенклатура добавлена не из числящегося за данным сотрудником",
						new[] { nameof(Items) });
			}

			foreach(var item in items) {
				if(item.Nomenclature == null)
					yield return new ValidationResult(
						$"Для \"{item.ItemName}\" необходимо выбрать складскую номенклатуру.",
						new[] { nameof(Items) });
				var barcodesCount = GetReturnBarcodesCount(item);
				if(barcodesCount > 0 && item.Amount != barcodesCount)
					yield return new ValidationResult(
						$"Для \"{item.ItemName}\" количество должно быть равно количеству выбранных штрихкодов.",
						new[] { nameof(Items) });
				switch(item.ReturnFrom) {
					case ReturnFrom.Employee:
						if(item.Amount > item.MaxAmount)
							yield return new ValidationResult(
								$" \"{item.ItemName}\" указано количество больше выданного сотруднику.",
								new[] { nameof(Items) });
						break;
					case ReturnFrom.DutyNorm:
						if(item.Amount > item.MaxAmount)
							yield return new ValidationResult(
								$" \"{item.ItemName}\" указано количество больше выданного по дежурной норме.",
								new[] { nameof(Items) });
						break;
					case ReturnFrom.OverNorm:
						if(item.Amount > item.MaxAmount)
							yield return new ValidationResult(
								$" \"{item.ItemName}\" указано количество больше выданного вне нормы.",
								new[] { nameof(Items) });
						break;
				}
			}
		}

		#endregion

		private int GetReturnBarcodesCount(ReturnItem item) {
			switch(item.ReturnFrom) {
				case ReturnFrom.Employee:
					return item.ReturnFromEmployeeOperation.BarcodeOperations.Count;
				case ReturnFrom.DutyNorm:
					return item.ReturnFromDutyNormOperation.BarcodeOperations.Count;
				case ReturnFrom.OverNorm:
					return item.ReturnFromOverNormOperation.BarcodeOperations.Count;
				default:
					return 0;
			}
		}

		#region Строки документа
		public virtual ReturnItem AddItem(EmployeeIssueOperation issuedOperation, int count, ServiceClaim claim = null) {
			if(issuedOperation.Issued == 0)
				throw new InvalidOperationException("Этот метод можно использовать только с операциями выдачи.");

			return FindUnmarkedItem(p => DomainHelper.EqualDomainObjects(p.IssuedEmployeeOnOperation, issuedOperation))
				?? AddNewItem(new ReturnItem(this, issuedOperation, count, claim));
		}

		public virtual ReturnItem AddItem(DutyNormIssueOperation issuedOperation, int count, ServiceClaim claim = null) {
			if(issuedOperation.Issued == 0)
				throw new InvalidOperationException("Этот метод можно использовать только с операциями выдачи.");

			return FindUnmarkedItem(p => DomainHelper.EqualDomainObjects(p.IssuedDutyNormOnOperation, issuedOperation))
				?? AddNewItem(new ReturnItem(this, issuedOperation, count, claim));
		}

		public virtual ReturnItem AddItem(OverNormOperation issuedOperation, int count, ServiceClaim claim = null) {
			if(issuedOperation.WarehouseOperation?.ExpenseWarehouse == null)
				throw new InvalidOperationException("Этот метод можно использовать только с операциями выдачи вне нормы.");

			return FindUnmarkedItem(
				p => DomainHelper.EqualDomainObjects(p.IssuedOverNormOperation, issuedOperation),
				"Номенклатура из этой выдачи вне нормы уже добавлена. Пропускаем...")
				?? AddNewItem(new ReturnItem(this, issuedOperation, count, claim));
		}

		public virtual ReturnItem AddItem(EmployeeIssueOperation issuedOperation, Barcode barcode, ServiceClaim claim = null) {
			if(issuedOperation.Issued == 0)
				throw new InvalidOperationException("Этот метод можно использовать только с операциями выдачи.");

			return AddMarkedItem(barcode, () => new ReturnItem(this, issuedOperation, 1, claim, new[] { barcode }));
		}

		public virtual ReturnItem AddItem(DutyNormIssueOperation issuedOperation, Barcode barcode, ServiceClaim claim = null) {
			if(issuedOperation.Issued == 0)
				throw new InvalidOperationException("Этот метод можно использовать только с операциями выдачи.");

			return AddMarkedItem(barcode, () => new ReturnItem(this, issuedOperation, 1, claim, new[] { barcode }));
		}

		public virtual ReturnItem AddItem(OverNormOperation issuedOperation, Barcode barcode, ServiceClaim claim = null) {
			if(issuedOperation.WarehouseOperation?.ExpenseWarehouse == null)
				throw new InvalidOperationException("Этот метод можно использовать только с операциями выдачи вне нормы.");

			return AddMarkedItem(barcode, () => new ReturnItem(this, issuedOperation, 1, claim, new[] { barcode }));
		}

		private ReturnItem FindUnmarkedItem(Func<ReturnItem, bool> isSameIssue,
			string duplicateWarning = "Номенклатура из этой выдачи уже добавлена. Пропускаем...") {
			var existing = Items.FirstOrDefault(p => isSameIssue(p) && p.CanEditAmount);
			if(existing != null)
				logger.Warn(duplicateWarning);
			return existing;
		}

		private ReturnItem AddMarkedItem(Barcode barcode, Func<ReturnItem> createItem) {
			if(barcode == null)
				throw new ArgumentNullException(nameof(barcode));

			return FindItemByBarcode(barcode) ?? AddNewItem(createItem());
		}

		private ReturnItem AddNewItem(ReturnItem item) {
			Items.Add(item);
			return item;
		}

		public virtual ReturnItem FindItemByBarcode(Barcode barcode) =>
			Items.FirstOrDefault(item => item.Barcodes.Any(x => DomainHelper.EqualDomainObjects(x, barcode)));

		public virtual void RemoveItem(ReturnItem item) {
			Items.Remove (item);
		}
		#endregion

		public virtual void UpdateOperations(IUnitOfWork uow) {
			Items.ToList().ForEach(x => x.UpdateOperations(uow));
		}

		public virtual void UpdateEmployeeWearItems(IUnitOfWork uow) {
			foreach(var item in items) {
				if(item.ReturnFrom == ReturnFrom.Employee && item.EmployeeCard != null) {
					item.EmployeeCard.FillWearReceivedInfo(new EmployeeIssueRepository(uow));
					item.EmployeeCard.UpdateNextIssue(uow, Items.Where(i =>
							i.ReturnFrom == ReturnFrom.Employee
							&& DomainHelper.EqualDomainObjects(i.EmployeeCard, item.EmployeeCard))
						.Select(x => x.IssuedEmployeeOnOperation.ProtectionTools)
						.Where(x => x != null).Distinct().ToArray());
				}
				// TODO Пересчитать start_of_use, autowriteoff в возврате, выдаче и списании деж. нормы
			}

		}
	}
}
