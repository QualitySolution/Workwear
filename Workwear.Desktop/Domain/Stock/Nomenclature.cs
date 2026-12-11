using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using QS.DomainModel.Entity;
using QS.DomainModel.UoW;
using QS.Extensions.Observable.Collections.List;
using QS.HistoryLog;
using Workwear.Domain.ClothingService;
using Workwear.Domain.Company;
using Workwear.Domain.Regulations;
using Workwear.Domain.Sizes;
using Workwear.Repository.Stock;
using Workwear.Tools;

namespace Workwear.Domain.Stock {
	[Appellative (Gender = GrammaticalGender.Feminine,
		NominativePlural = "номенклатура",
		Nominative = "номенклатура",
		Genitive = "номенклатуры",
		GenitivePlural = "номенклатур"
		)]
	[HistoryTrace]
	public class Nomenclature: PropertyChangedBase, IDomainObject, IValidatableObject
	{
		private static NLog.Logger logger = NLog.LogManager.GetCurrentClassLogger();
		
		#region Свойства
		public virtual int Id { get; set; }

		private string name;
		[Display (Name = "Название")]
		[Required (ErrorMessage = "Название номенклатуры должно быть заполнено.")]
		[StringLength(240)]
		public virtual string Name {
			get => name;
			set => SetField (ref name, value?.Trim());
		}

		private ItemsType type;
		[Display (Name = "Группа номенклатур")]
		[Required (ErrorMessage = "Номенклатурная группа должна быть указана.")]
		public virtual ItemsType Type {
			get => type;
			set => SetField (ref type, value);
		}
		private ClothesSex sex;
		[Display (Name = "Пол одежды")]
		public virtual ClothesSex Sex {
			get => sex;
			set => SetField (ref sex, value);
		}
		private string comment;
		[Display(Name = "Комментарий")]
		public virtual string Comment {
			get => comment;
			set => SetField(ref comment, value);
		}
		private string number;
		[Display(Name = "Номенклатурный номер")]
		[StringLength(20)]
		public virtual string Number {
			get => number;
			set => SetField(ref number, value?.Trim());
		}

		private string gtin;
		[Display(Name = "Штрихкод товара (GTIN)")]
		[StringLength(14)]
		public virtual string Gtin {
			get => gtin;
			set => SetField(ref gtin, value?.Trim());
		}

		private string additionalInfo;
		[Display(Name = "Модель, марка, артикул, класс защиты СИЗ, дерматологических СИЗ")]
		public virtual string AdditionalInfo {
			get => additionalInfo;
			set => SetField(ref additionalInfo, value);
		}
		private string protectionProperties;
		[Display(Name = "Защитные свойства")]
		[StringLength(120)]
		public virtual string ProtectionProperties {
			get => protectionProperties;
			set => SetField(ref protectionProperties, value);
		}
		private string protectionClass;
		[Display(Name = "Класс защиты")]
		[StringLength(16)]
		public virtual string ProtectionСlass {
			get => protectionClass;
			set => SetField(ref protectionClass, value);
		}
		private int weight;
		[Display(Name = "Вес")]
		public virtual int Weight {
			get => weight;
			set => SetField(ref weight, value);
		}
		private int? serviceLifeDays;
		[Display(Name = "Срок эксплуатации (дней)")]
		[Range(1, int.MaxValue, ErrorMessage = "Некорректный срок эксплуатации.")]
		public virtual int? ServiceLifeDays {
			get => serviceLifeDays;
			set => SetField(ref serviceLifeDays, value);
		}

		private string catalogId;
		[Display(Name = "ID каталога")]
		[StringLength(24, ErrorMessage = "Максимальная длинна идентификатора в каталоге - 24 символа.")]
		public virtual string CatalogId {
			get => catalogId;
			set => SetField(ref catalogId, value);
		}
		private bool archival;
		[Display(Name ="Архивная")]
		public virtual bool Archival {
			get => archival;
			set => SetField(ref archival, value);
		}
		
		private decimal? saleCost;
		[Display(Name = "Цена Продажи")]
		public virtual decimal? SaleCost {
			get => saleCost;
			set => SetField(ref saleCost, value);
		}		
		
		private decimal? rentCost;
		[Display(Name = "Цена Аренды")]
		public virtual decimal? RentCost {
			get => rentCost;
			set => SetField(ref rentCost, value);
		}
		
		private float? rating;
		[Display(Name ="Средняя оценка")]
		public virtual float? Rating {
			get => rating;
			set => SetField(ref rating, value);
		}

		private int? ratingCount;

		[Display(Name = "Количество оценок")]
		public virtual int? RatingCount {
			get => ratingCount;
			set => SetField(ref ratingCount, value);
		}

		private bool useBarcode;
		[Display(Name ="Использовать маркировку")]
		public virtual bool UseBarcode {
			get => useBarcode;
			set => SetField(ref useBarcode, value);
		}
		
		private bool washable;
		[Display(Name ="Можно стирать")]
		public virtual bool Washable {
			get => washable;
			set => SetField(ref washable, value);
		}
		#endregion
		#region Рассчетные
		public virtual string TypeName => Type.Name;
		public virtual string GetAmountAndUnitsText(int amount) => 
			Type?.Units?.MakeAmountShortStr(amount) ?? amount.ToString();
		#endregion
		
		public Nomenclature () { }
		#region IValidatableObject implementation
		public virtual IEnumerable<ValidationResult> Validate (ValidationContext validationContext) {
			var baseParameters = (BaseParameters)validationContext.Items[nameof(BaseParameters)];
			if (Archival && baseParameters.CheckBalances) {
				var uow = (IUnitOfWork) validationContext.Items[nameof(IUnitOfWork)];
				var repository = new StockRepository(uow);
				var nomenclatures = new List<Nomenclature>() {this};
				var warehouses = uow.Query<Warehouse>().List();
				foreach (var warehouse in warehouses) {
					var anyBalance = repository.StockBalances(warehouse, nomenclatures, DateTime.Now)
						.Where(x => x.Amount > 0);
					foreach (var position in anyBalance) {
						yield return new ValidationResult(
							"Архивная номенклатура не должна иметь остатков на складе" +
							$" склад {warehouse.Name} содержит {position.StockPosition.Title} в кол-ве {position.Amount} шт.");
					}
				}
			}

			if(NomenclatureSizes.Any()) {
				var duplicates = NomenclatureSizes
					.GroupBy(x => (x.Height, Size: x.WearSize))
					.Where(g => g.Count() > 1)
					.SelectMany(x => x)
					.ToList();
				
				foreach(var item in duplicates.Select(x => x.Title).Distinct()) {
					yield return new ValidationResult(
						$"Не должно быть повторяющихся вариантов размеров. {item} повторяется.");
				}
			}
		}
		#endregion
		#region Функции
		public virtual decimal? CalculateWearByServiceLife(DateTime start, DateTime atDate, decimal initialWear) {
			if(ServiceLifeDays.GetValueOrDefault() <= 0)
				return null;
			if(atDate.Date <= start.Date)
				return initialWear;
			
			return Math.Round(initialWear + (decimal)(atDate.Date - start.Date).Days / ServiceLifeDays.Value, 2);
		}

		public virtual bool MatchingEmployeeSex(Sex employeeSex) {
			if(Sex == ClothesSex.Universal)
				return true;
			switch(employeeSex) {
				case Workwear.Domain.Company.Sex.F:
					return Sex == ClothesSex.Women;
				case Workwear.Domain.Company.Sex.M:
					return Sex == ClothesSex.Men;
				default:
					return false;
			}
		}
		
		public virtual void CopyFrom(Nomenclature nomenclature) {
			Name = nomenclature.Name;
			Type = nomenclature.Type;
			Number = nomenclature.Number;
			Gtin = nomenclature.Gtin;
			Sex = nomenclature.Sex;
			Comment = nomenclature.Comment;
			Archival = nomenclature.Archival;
			SaleCost = nomenclature.SaleCost;
			UseBarcode = nomenclature.UseBarcode;
			AdditionalInfo = nomenclature.AdditionalInfo;
			ProtectionProperties = nomenclature.ProtectionProperties;
			ProtectionСlass = nomenclature.ProtectionСlass;
			Weight = nomenclature.Weight;
			ServiceLifeDays = nomenclature.ServiceLifeDays;

			foreach(var pt in nomenclature.ProtectionTools) 
				ProtectionTools.Add(pt);
		}
		#endregion
		
		#region ProtectionTools
		private IObservableList<ProtectionTools> protectionTools = new ObservableList<ProtectionTools>();
		[Display(Name = "Номенклатура нормы")]
		public virtual IObservableList<ProtectionTools> ProtectionTools {
			get => protectionTools;
			set => SetField(ref protectionTools, value);
		}

		public virtual void AddProtectionTools(ProtectionTools protectionTools)
		{
			if(ProtectionTools.Any(p => DomainHelper.EqualDomainObjects(p, protectionTools))) {
				logger.Warn("Номенклатура нормы уже добавлена. Пропускаем...");
				return;
			}
			ProtectionTools.Add(protectionTools);
		}

		public virtual void RemoveProtectionTools(ProtectionTools protectionTools)
		{
			ProtectionTools.Remove(protectionTools);
		}
		#endregion
		
		#region Размеры номенклатуры
		private IObservableList<NomenclatureSizes> nomenclatureSizes = new ObservableList<NomenclatureSizes>();
		[Display(Name = "Варианты размеров номенклатуры")]
		public virtual IObservableList<NomenclatureSizes> NomenclatureSizes {
			get => nomenclatureSizes;
			set => SetField(ref nomenclatureSizes, value);
		}
		#endregion
		
		#region Обслуживание одежды
		private IObservableList<Service> useServices = new ObservableList<Service>();
		[Display(Name = "Услуги обслуживания")]
		public virtual IObservableList<Service> UseServices {
			get => useServices;
			set => SetField(ref useServices, value);
		}

		public virtual void AddService(Service service) {
			if(UseServices.Any(p => DomainHelper.EqualDomainObjects(p, service))) {
				logger.Warn("Услуга уже добавлена. Пропускаем...");
				return;
			}
			UseServices.Add(service);
		}

		public virtual void RemoveService(Service service) => UseServices.Remove(service);

		#endregion

	}
}
