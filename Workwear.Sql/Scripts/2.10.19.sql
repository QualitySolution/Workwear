-- Штрихкод товара в номенклатуре
ALTER TABLE `nomenclature`
	ADD COLUMN `gtin` VARCHAR(14) NULL DEFAULT NULL AFTER `number`;
-- Срок эксплуатации номенклатуры
ALTER TABLE nomenclature
	ADD COLUMN `service_life_days` INT NULL DEFAULT NULL COMMENT 'Срок эксплуатации в днях';
