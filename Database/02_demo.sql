BEGIN;
INSERT INTO warehouse (name,kind) VALUES
    ('Основной склад','Основной'), ('Зона приёмки','Временный'), ('Склад брака','Бракованный');
INSERT INTO product (sku,name,category,description,unit)
    VALUES ('PN-100','Насосная станция НС-100','Промышленное оборудование','Станция циркуляции воды','шт.');
INSERT INTO material (code,name,kind,unit,minimum_stock,market_price) VALUES
    ('MT-001','Стальной лист','Сырьё','кг',20,112.50),
    ('MT-002','Электродвигатель 1,5 кВт','Комплектующее','шт.',5,8200);
INSERT INTO supplier (tax_id,name,contacts,rating,payment_terms) VALUES
    ('7701234567','МеталлКомплект','order@example.test',5,'Оплата по счёту в течение 10 дней'),
    ('770123456789','ЭлектроПривод','sales@example.test',4,'Предоплата 30%');
INSERT INTO supplier_material (supplier_id,material_id,lead_days,discount,minimum_quantity)
    SELECT s.id,m.id,7,5,10 FROM supplier s,material m WHERE s.tax_id='7701234567' AND m.code='MT-001';
INSERT INTO employee (number,full_name,job_title,department,pay_type,pay_rate)
    VALUES ('001','Иванов Алексей Сергеевич','Мастер','Производство','Почасовая',550);
INSERT INTO qualification (name) VALUES ('Сборка оборудования');
INSERT INTO employee_qualification (employee_id,qualification_id)
    SELECT e.id,q.id FROM employee e,qualification q WHERE e.number='001' AND q.name='Сборка оборудования';
INSERT INTO equipment (inventory_number,model,kind,specifications,commissioned_on,status,maintenance_schedule)
    VALUES ('EQ-001','Стенд С-100','Испытательный стенд','Рабочее давление до 10 бар','2024-09-10','В работе','Первый понедельник каждого месяца');
INSERT INTO client (name,contacts) VALUES ('ПромСервис','contact@example.test');
INSERT INTO bill_of_materials (product_id,material_id,quantity)
    SELECT p.id,m.id,CASE WHEN m.code='MT-001' THEN 5 ELSE 1 END
    FROM product p,material m WHERE p.sku='PN-100' AND m.code IN ('MT-001','MT-002');
INSERT INTO tech_route (product_id,name) SELECT id,'Основной' FROM product WHERE sku='PN-100';
INSERT INTO tech_operation (route_id,position,name,qualification_id,equipment_kind)
    SELECT r.id,v.position,v.name,q.id,v.equipment_kind FROM tech_route r
    JOIN product p ON p.id=r.product_id
    CROSS JOIN (VALUES (1,'Заготовка',NULL,NULL),(2,'Сборка','Сборка оборудования',NULL),
        (3,'Тестирование',NULL,'Испытательный стенд'),(4,'Упаковка',NULL,NULL))
        AS v(position,name,qualification,equipment_kind)
    LEFT JOIN qualification q ON q.name=v.qualification WHERE p.sku='PN-100' AND r.name='Основной';
COMMIT;
