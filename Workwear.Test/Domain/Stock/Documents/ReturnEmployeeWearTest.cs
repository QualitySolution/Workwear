using System;
using NUnit.Framework;
using Workwear.Domain.Operations;
using Workwear.Domain.Stock;
using Workwear.Domain.Stock.Documents;

namespace Workwear.Test.Domain.Stock.Documents {
	[TestFixture]
	public class ReturnEmployeeWearTest {
		[TestCase("2026-04-01", "2026-04-11", null, 100, "2026-05-01", 0, 0.20,
			Description = "При возврате и списании новой вещи с сотрудника без даты окончания по норме износ рассчитывается по сроку эксплуатации от даты начала использования и составляет 20%.")]
		[TestCase("2026-04-01", "2026-04-11", null, 100, "2026-05-01", 0.90, 1.10,
			Description = "При возврате и списании с сотрудника расчёт по сроку эксплуатации может увеличить износ с 90 до 110%.")]
		[TestCase("2026-04-01", "2026-04-11", "2026-07-20", 100, "2026-04-06", 0.25, 0.25,
			Description = "При возврате и списании с сотрудника до даты начала использования сохраняется исходный износ 25%.")]
		[TestCase("2026-04-01", null, "2026-07-10", 100, "2026-04-21", 0.25, 0.40,
			Description = "При возврате и списании с сотрудника без даты начала использования период по норме отсчитывается от даты выдачи. Износ возрастает с 25 до 40%.")]
		[TestCase("2026-04-01", null, null, 100, "2026-04-21", 0.25, 0.45,
			Description = "При возврате и списании с сотрудника без дат начала использования и окончания по норме срок эксплуатации отсчитывается от даты выдачи. Износ возрастает с 25 до 45%.")]
		[TestCase("2026-04-01", null, null, null, "2026-04-21", 0.25, 0.25,
			Description = "При возврате и списании с сотрудника без даты окончания по норме и срока эксплуатации сохраняется исходный износ 25%.")]
		[TestCase("2026-09-01", "2026-12-01", "2027-03-11", 100, "2027-01-10", 0.25, 0.55,
			Description = "При возврате и списании с сотрудника период по норме отсчитывается от даты начала использования. Три месяца между выдачей и началом использования в расчёт износа не входят.")]
		[TestCase("2026-09-01", "2026-12-01", null, 100, "2027-01-20", 0.25, 0.75,
			Description = "При возврате и списании с сотрудника без даты окончания по норме учитывается 50 дней эксплуатации с даты начала использования. Износ возрастает с 25 до 75%.")]
		public void EmployeeReturnAndWriteoff(
			DateTime issuedOn, DateTime? startOfUse, DateTime? expiryByNorm, int? serviceLifeDays,
			DateTime documentDate, decimal initialWear, decimal expectedWear) {
			var issue = new EmployeeIssueOperation {
				Nomenclature = new Nomenclature { LifeDays = serviceLifeDays },
				OperationTime = issuedOn,
				StartOfUse = startOfUse,
				ExpiryByNorm = expiryByNorm,
				WearPercent = initialWear,
				Issued = 1
			};
			var returnDocument = new Return { Date = documentDate };
			var writeoff = new Writeoff { Date = documentDate };

			Assert.That(returnDocument.AddItem(issue, 1).WearPercent, Is.EqualTo(expectedWear), "Износ при возврате");
			Assert.That(writeoff.AddItem(issue, 1).WearPercent, Is.EqualTo(expectedWear), "Износ при списании");
		}
	}
}
