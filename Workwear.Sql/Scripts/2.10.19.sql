-- Штрихкод товара в номенклатуре
ALTER TABLE `nomenclature`
	ADD COLUMN `gtin` VARCHAR(14) NULL DEFAULT NULL AFTER `number`;
