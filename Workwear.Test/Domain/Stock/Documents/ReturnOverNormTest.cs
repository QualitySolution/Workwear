using System;
using NUnit.Framework;
using Workwear.Domain.Operations;
using Workwear.Domain.Stock;
using Workwear.Domain.Stock.Documents;

namespace Workwear.Test.Domain.Stock.Documents {
	[TestFixture]
	public class ReturnOverNormTest {
		[TestCase(100, 0.25, 0.45,
			Description = "При возврате выдачи вне нормы 20 дней эксплуатации из 100 увеличивают износ с 25 до 45% в строке возврата и складской операции.")]
		[TestCase(100, 1.25, 1.45,
			Description = "При возврате выдачи вне нормы износ свыше 100% допустим. В строке возврата и складской операции износ возрастает со 125 до 145%.")]
		[TestCase(null, 0.25, 0.25,
			Description = "При возврате выдачи вне нормы без срока эксплуатации исходный износ 25% сохраняется в строке возврата и складской операции.")]
		public void OverNormReturn(int? serviceLifeDays, decimal initialWear, decimal expectedWear) {
			var nomenclature = new Nomenclature { LifeDays = serviceLifeDays };
			var issue = new OverNormOperation {
				Nomenclature = nomenclature,
				OperationTime = new DateTime(2026, 4, 1, 13, 0, 0),
				WearPercent = initialWear,
				WarehouseOperation = new WarehouseOperation { Nomenclature = nomenclature, ExpenseWarehouse = new Warehouse(), WearPercent = initialWear }
			};
			var document = new Return { Date = new DateTime(2026, 4, 21) };
			var item = document.AddItem(issue, 1);

			Assert.That(item.WearPercent, Is.EqualTo(expectedWear));
			Assert.That(item.WarehouseOperation.WearPercent, Is.EqualTo(expectedWear));
		}
	}
}
