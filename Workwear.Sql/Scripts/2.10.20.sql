-- Из потребностей сотрудника по одной номенклатуре нормы оставляем новейшую запись.
DELETE older
FROM employee_cards_item AS older
JOIN employee_cards_item AS newer
  ON newer.employee_id = older.employee_id
 AND newer.protection_tools_id = older.protection_tools_id
 AND newer.id > older.id;

-- Ограничение уникальностю потребностей
ALTER TABLE employee_cards_item
    ADD UNIQUE KEY employee_cards_item_employee_tools_unique (employee_id, protection_tools_id);
