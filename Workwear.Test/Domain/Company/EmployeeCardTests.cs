using System;
using System.Linq;
using NSubstitute;
using NSubstitute.ReturnsExtensions;
using NUnit.Framework;
using QS.Extensions.Observable.Collections.List;
using Workwear.Domain.Company;
using Workwear.Domain.Regulations;

namespace Workwear.Test.Domain.Company
{
	[TestFixture(TestOf = typeof(EmployeeCard))]
	public class EmployeeCardTests
	{
		[Test(Description = "При смене нормы до сохранения переиспользуется сохранённая потребность по тому же СИЗ.")]
		public void UpdateWorkwearItems_ReassignBeforeSave_ReusesSavedItem() {
			var firstNorm = new Norm { Id = 1 };
			firstNorm.AddItem(new ProtectionTools { Id = 10 });
			var secondNorm = new Norm { Id = 2 };
			var secondItem = secondNorm.AddItem(new ProtectionTools { Id = 10 });
			var employee = new EmployeeCard { Id = 1 };
			employee.AddUsedNorm(firstNorm);
			var saved = employee.WorkwearItems.Single();
			saved.Id = 5;

			employee.RemoveUsedNorm(firstNorm);
			employee.AddUsedNorm(secondNorm);

			Assert.That(employee.WorkwearItems.Single(), Is.SameAs(saved));
			Assert.That(saved.ActiveNormItem, Is.SameAs(secondItem));
			Assert.That(employee.RemovedWorkwearItems, Is.Empty);
		}

		[Test(Description = "Две нормы с разными экземплярами одного СИЗ создают одну потребность сотрудника.")]
		public void UpdateWorkwearItems_SameProtectionToolsId_CreatesOneRequirement() {
			var firstNorm = new Norm { Id = 1 };
			firstNorm.AddItem(new ProtectionTools { Id = 10 });
			var secondNorm = new Norm { Id = 2 };
			secondNorm.AddItem(new ProtectionTools { Id = 10 });
			var employee = new EmployeeCard();

			employee.AddUsedNorms(new[] { firstNorm, secondNorm });

			Assert.That(employee.WorkwearItems, Has.Count.EqualTo(1));
		}

		[Test(Description = "После замены ссылок на СИЗ пересчёт оставляет одну потребность по норме с большей годовой выдачей.")]
		public void UpdateWorkwearItems_ReplaceProtectionTools_MergesRequirements() {
			var source = new ProtectionTools { Id = 1 };
			var target = new ProtectionTools { Id = 2 };
			var firstNorm = new Norm { Id = 1 };
			var firstItem = firstNorm.AddItem(source);
			var secondNorm = new Norm { Id = 2 };
			var secondItem = secondNorm.AddItem(target);
			secondItem.Amount = 2;
			var employee = new EmployeeCard();
			employee.AddUsedNorms(new[] { firstNorm, secondNorm });

			employee.WorkwearItems.Single(x => x.ProtectionTools == source).ProtectionTools = target;
			firstItem.ProtectionTools = target;
			employee.UpdateWorkwearItemsCollection();

			Assert.That(employee.WorkwearItems, Has.Count.EqualTo(1));
			Assert.That(employee.WorkwearItems.Single().ActiveNormItem, Is.SameAs(secondItem));
		}

		[Test(Description = "Проверяем что корректно объединяем 2 нормы")]
		public void UpdateWorkwearItems_MergeTwoNorms()
		{
			var protectionTools = Substitute.For<ProtectionTools>();
			var protectionTools2 = Substitute.For<ProtectionTools>();
			var protectionTools3 = Substitute.For<ProtectionTools>();
			
			var norm1 = Substitute.For<Norm>();
			var norm1item1 = Substitute.For<NormItem>();
			norm1item1.ProtectionTools.Returns(protectionTools);
			norm1item1.NormCondition.ReturnsNull();
			var norm1item2 = Substitute.For<NormItem>();
			norm1item2.ProtectionTools.Returns(protectionTools2);
			norm1item2.AmountPerYear.Returns(2);
			norm1item2.NormCondition.ReturnsNull();
			var items = new ObservableList<NormItem> { norm1item1, norm1item2 };
			norm1.Items.Returns(items);
			
			var norm2 = Substitute.For<Norm>();
			var norm2item1 = Substitute.For<NormItem>();
			norm2item1.ProtectionTools.Returns(protectionTools2);
			norm2item1.AmountPerYear.Returns(5);
			norm2item1.NormCondition.ReturnsNull();
			var norm2item2 = Substitute.For<NormItem>();
			norm2item2.ProtectionTools.Returns(protectionTools3);
			norm2item2.NormCondition.ReturnsNull();
			var items2 = new ObservableList<NormItem> { norm2item1, norm2item2 };
			norm2.Items.Returns(items2);
			
			var employee = new EmployeeCard();
			employee.AddUsedNorm(norm1);
			employee.AddUsedNorm(norm2);

			//Происходит автоматически
			//employee.UpdateWorkwearItems();
			Assert.That(employee.WorkwearItems, Has.Count.EqualTo(3));
			var item1 = employee.WorkwearItems.First(x => x.ProtectionTools == protectionTools);
			Assert.That(item1.ActiveNormItem, Is.EqualTo(norm1item1));
			var item2 = employee.WorkwearItems.First(x => x.ProtectionTools == protectionTools2);
			Assert.That(item2.ActiveNormItem, Is.EqualTo(norm2item1));
			var item3 = employee.WorkwearItems.First(x => x.ProtectionTools == protectionTools3);
			Assert.That(item3.ActiveNormItem, Is.EqualTo(norm2item2));
		}
		
		[Test(Description = "Проверяем что корректно объединяем 2 нормы, при срабатывании доп условий у одной из норм")]
		public void UpdateWorkwearItems_MergeTwoNorms_ConditionCase()
		{
			var employee = new EmployeeCard();
			
			var protectionTools = Substitute.For<ProtectionTools>();
			var protectionTools2 = Substitute.For<ProtectionTools>();
			var protectionTools3 = Substitute.For<ProtectionTools>();
			
			var failCondition = Substitute.For<NormCondition>();
			failCondition.MatchesForEmployee(employee).Returns(false);
			
			var norm1 = Substitute.For<Norm>();
			var norm1item1 = Substitute.For<NormItem>();
			norm1item1.ProtectionTools.Returns(protectionTools);
			norm1item1.NormCondition.ReturnsNull();
			var norm1item2 = Substitute.For<NormItem>();
			norm1item2.ProtectionTools.Returns(protectionTools2);
			norm1item2.AmountPerYear.Returns(5);
			norm1item2.NormCondition.Returns(failCondition);
			var items = new ObservableList<NormItem> { norm1item1, norm1item2 };
			norm1.Items.Returns(items);
			
			var norm2 = Substitute.For<Norm>();
			var norm2item1 = Substitute.For<NormItem>();
			norm2item1.ProtectionTools.Returns(protectionTools2);
			norm2item1.AmountPerYear.Returns(2);
			norm2item1.NormCondition.ReturnsNull();
			var norm2item2 = Substitute.For<NormItem>();
			norm2item2.ProtectionTools.Returns(protectionTools3);
			norm2item2.NormCondition.ReturnsNull();
			var items2 = new ObservableList<NormItem> { norm2item1, norm2item2 };
			norm2.Items.Returns(items2);
			
			employee.AddUsedNorm(norm1);
			employee.AddUsedNorm(norm2);

			//Происходит автоматически
			//employee.UpdateWorkwearItems();
			Assert.That(employee.WorkwearItems, Has.Count.EqualTo(3));
			var item1 = employee.WorkwearItems.First(x => x.ProtectionTools == protectionTools);
			Assert.That(item1.ActiveNormItem, Is.EqualTo(norm1item1));
			var item2 = employee.WorkwearItems.First(x => x.ProtectionTools == protectionTools2);
			Assert.That(item2.ActiveNormItem, Is.EqualTo(norm2item1));
			var item3 = employee.WorkwearItems.First(x => x.ProtectionTools == protectionTools3);
			Assert.That(item3.ActiveNormItem, Is.EqualTo(norm2item2));
		}
		
		[Test(Description = "Проверяем что корректно объединяем 2 нормы, при срабатывании доп условий у одной из норм. (Как предыдущий но в обратной последовательности обработки норм)")]
		public void UpdateWorkwearItems_MergeTwoNorms_Condition_ReverseCase()
		{
			var employee = new EmployeeCard();
			
			var protectionTools = Substitute.For<ProtectionTools>();
			var protectionTools2 = Substitute.For<ProtectionTools>();
			var protectionTools3 = Substitute.For<ProtectionTools>();
			
			var failCondition = Substitute.For<NormCondition>();
			failCondition.MatchesForEmployee(employee).Returns(false);
			
			var norm1 = Substitute.For<Norm>();
			var norm1item1 = Substitute.For<NormItem>();
			norm1item1.ProtectionTools.Returns(protectionTools);
			norm1item1.NormCondition.ReturnsNull();
			var norm1item2 = Substitute.For<NormItem>();
			norm1item2.ProtectionTools.Returns(protectionTools2);
			norm1item2.AmountPerYear.Returns(5);
			norm1item2.NormCondition.Returns(failCondition);
			var items = new ObservableList<NormItem> { norm1item1, norm1item2 };
			norm1.Items.Returns(items);
			
			var norm2 = Substitute.For<Norm>();
			var norm2item1 = Substitute.For<NormItem>();
			norm2item1.ProtectionTools.Returns(protectionTools2);
			norm2item1.AmountPerYear.Returns(2);
			norm2item1.NormCondition.ReturnsNull();
			var norm2item2 = Substitute.For<NormItem>();
			norm2item2.ProtectionTools.Returns(protectionTools3);
			norm2item2.NormCondition.ReturnsNull();
			var items2 = new ObservableList<NormItem> { norm2item1, norm2item2 };
			norm2.Items.Returns(items2);
			
			employee.AddUsedNorm(norm2);
			employee.AddUsedNorm(norm1);

			//Происходит автоматически
			//employee.UpdateWorkwearItems();
			Assert.That(employee.WorkwearItems, Has.Count.EqualTo(3));
			var item1 = employee.WorkwearItems.First(x => x.ProtectionTools == protectionTools);
			Assert.That(item1.ActiveNormItem, Is.EqualTo(norm1item1));
			var item2 = employee.WorkwearItems.First(x => x.ProtectionTools == protectionTools2);
			Assert.That(item2.ActiveNormItem, Is.EqualTo(norm2item1));
			var item3 = employee.WorkwearItems.First(x => x.ProtectionTools == protectionTools3);
			Assert.That(item3.ActiveNormItem, Is.EqualTo(norm2item2));
		}
		
		[Test(Description = "Проверяем что при добавлении нормы обновляется потребность с учётом ограничения по полу ")]
		[TestCase(Sex.None, SexNormCondition.ForAll, ExpectedResult = 1)]
		[TestCase(Sex.F, SexNormCondition.ForAll, ExpectedResult = 1)]
		[TestCase(Sex.M, SexNormCondition.ForAll, ExpectedResult = 1)]
		[TestCase(Sex.None, SexNormCondition.OnlyMen, ExpectedResult = 0)]
		[TestCase(Sex.F, SexNormCondition.OnlyMen, ExpectedResult = 0)]
		[TestCase(Sex.M, SexNormCondition.OnlyMen, ExpectedResult = 1)]
		[TestCase(Sex.None, SexNormCondition.OnlyWomen, ExpectedResult = 0)]
		[TestCase(Sex.F, SexNormCondition.OnlyWomen, ExpectedResult = 1)]
		[TestCase(Sex.M, SexNormCondition.OnlyWomen, ExpectedResult = 0)]
		public int UpdateWorkwearItems_SexCondition(Sex employeeSex, SexNormCondition sexNormCondition) {
			
			var protectionTools = Substitute.For<ProtectionTools>();
			var norm = new Norm();
			var normCondition = new NormCondition() { SexNormCondition = sexNormCondition };
			norm.AddItem(protectionTools).NormCondition = normCondition;
			var employee = new EmployeeCard() { Sex = employeeSex };
			employee.AddUsedNorm(norm);

			return employee.WorkwearItems.Count;
		}
		
		[Test(Description = "Проверяем что наличие дефолтного условия нормы не влияет на количество потребностей.")]
		[TestCase(Sex.None)]
		[TestCase(Sex.F)]
		[TestCase(Sex.M)]
		public void WorkwearItemsCount_WithCondition_equal_NotCondition(Sex employeeSex) {
			
			var protectionTools = Substitute.For<ProtectionTools>();
			var normWithoutCondition = new Norm();
			normWithoutCondition.AddItem(protectionTools);
			var employeeWithoutCondition = new EmployeeCard() { Sex = employeeSex };
			employeeWithoutCondition.AddUsedNorm(normWithoutCondition);
			
			var normWithCondition = new Norm();
			normWithCondition.AddItem(protectionTools).NormCondition = new NormCondition();
			var employeeWithCondition = new EmployeeCard() { Sex = employeeSex };
			employeeWithCondition.AddUsedNorm(normWithCondition);

			Assert.That(employeeWithCondition.WorkwearItems.Count, Is.EqualTo(employeeWithoutCondition.WorkwearItems.Count));
		}
		
		[Test(Description = "Проверяем что при добавлении в норму обновляется количество потребностей")]
		public void UpdateWorkwearItems_AddItemToNorm() {
			
			var norm = new Norm();
			var protectionTools1 = Substitute.For<ProtectionTools>();
			norm.AddItem(protectionTools1);
			var employee = new EmployeeCard();
			employee.AddUsedNorm(norm);
			var before = employee.WorkwearItems.Count;
			
			var protectionTools2 = Substitute.For<ProtectionTools>();
			norm.AddItem(protectionTools2);
			employee.UpdateWorkwearItemsCollection();
			var after = employee.WorkwearItems.Count;
			
			Assert.That(after - before, Is.EqualTo(1));
		}
		
		[Test(Description = "Проверяем что при удалении из нормы обновляется количество потребностей")]
		public void UpdateWorkwearItems_RemoveItemFromNorm() {
			
			var norm = new Norm();
			var protectionTools1 = Substitute.For<ProtectionTools>();
			norm.AddItem(protectionTools1);
			var protectionTools2 = Substitute.For<ProtectionTools>();
			var secondItem = norm.AddItem(protectionTools2);
			var employee = new EmployeeCard();
			employee.AddUsedNorm(norm);
			var before = employee.WorkwearItems.Count;
			
			norm.RemoveItem(secondItem);
			employee.UpdateWorkwearItemsCollection();
			var after = employee.WorkwearItems.Count;
			
			Assert.That(after - before, Is.EqualTo(-1));
		}
	}
}
