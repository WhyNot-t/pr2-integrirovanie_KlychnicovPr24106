BEGIN;

CREATE TABLE app_role (
    code text PRIMARY KEY,
    title text NOT NULL UNIQUE
);
INSERT INTO app_role VALUES ('admin','Администратор'), ('supply','Снабжение'),
    ('production','Производство'), ('view','Наблюдатель');

CREATE TABLE app_user (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    login text NOT NULL UNIQUE CHECK (login = lower(login) AND length(login) >= 3),
    password_hash bytea NOT NULL,
    salt bytea NOT NULL,
    active boolean NOT NULL DEFAULT true
);
CREATE TABLE user_role (
    user_id integer REFERENCES app_user ON DELETE CASCADE,
    role_code text REFERENCES app_role,
    PRIMARY KEY (user_id, role_code)
);

CREATE TABLE product (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    sku text NOT NULL UNIQUE, name text NOT NULL, category text NOT NULL,
    description text, unit text NOT NULL, active boolean NOT NULL DEFAULT true
);
CREATE TABLE material (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    code text NOT NULL UNIQUE, name text NOT NULL,
    kind text NOT NULL CHECK (kind IN ('Сырьё','Комплектующее')),
    unit text NOT NULL, minimum_stock numeric(14,3) NOT NULL CHECK (minimum_stock >= 0),
    market_price numeric(14,2) NOT NULL CHECK (market_price >= 0)
);
CREATE TABLE supplier (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    tax_id text NOT NULL UNIQUE CHECK (tax_id ~ '^[0-9]{10}([0-9]{2})?$'),
    name text NOT NULL, contacts text NOT NULL,
    rating integer NOT NULL CHECK (rating BETWEEN 1 AND 5), payment_terms text NOT NULL
);
CREATE TABLE supplier_material (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    supplier_id integer NOT NULL REFERENCES supplier, material_id integer NOT NULL REFERENCES material,
    lead_days integer NOT NULL CHECK (lead_days >= 0),
    discount numeric(5,2) NOT NULL CHECK (discount BETWEEN 0 AND 100),
    minimum_quantity numeric(14,3) NOT NULL CHECK (minimum_quantity > 0),
    UNIQUE (supplier_id, material_id)
);
CREATE TABLE employee (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    number text NOT NULL UNIQUE, full_name text NOT NULL, job_title text NOT NULL,
    department text NOT NULL, pay_type text NOT NULL CHECK (pay_type IN ('Почасовая','Оклад')),
    pay_rate numeric(14,2) NOT NULL CHECK (pay_rate >= 0), active boolean NOT NULL DEFAULT true
);
CREATE TABLE qualification (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    name text NOT NULL UNIQUE
);
CREATE TABLE employee_qualification (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    employee_id integer NOT NULL REFERENCES employee, qualification_id integer NOT NULL REFERENCES qualification,
    UNIQUE (employee_id, qualification_id)
);
CREATE TABLE equipment (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    inventory_number text NOT NULL UNIQUE, model text NOT NULL, kind text NOT NULL,
    specifications text NOT NULL, commissioned_on date NOT NULL,
    status text NOT NULL CHECK (status IN ('В работе','В ремонте','На ТО','Списано')),
    maintenance_schedule text NOT NULL
);
CREATE TABLE warehouse (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    name text NOT NULL UNIQUE, kind text NOT NULL CHECK (kind IN ('Основной','Временный','Бракованный'))
);
CREATE TABLE stock_balance (
    warehouse_id integer REFERENCES warehouse,
    material_id integer REFERENCES material,
    quantity numeric(16,3) NOT NULL CHECK (quantity >= 0),
    PRIMARY KEY (warehouse_id, material_id)
);
CREATE TABLE bill_of_materials (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    product_id integer NOT NULL REFERENCES product, material_id integer NOT NULL REFERENCES material,
    quantity numeric(14,3) NOT NULL CHECK (quantity > 0),
    UNIQUE (product_id, material_id)
);
CREATE TABLE tech_route (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    product_id integer NOT NULL REFERENCES product, name text NOT NULL,
    UNIQUE (product_id, name)
);
CREATE TABLE tech_operation (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    route_id integer NOT NULL REFERENCES tech_route,
    position integer NOT NULL CHECK (position > 0), name text NOT NULL,
    qualification_id integer REFERENCES qualification, equipment_kind text,
    UNIQUE (route_id, position)
);
CREATE TABLE purchase_order (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    supplier_id integer NOT NULL REFERENCES supplier, ordered_on date NOT NULL, expected_on date NOT NULL,
    CHECK (expected_on >= ordered_on)
);
CREATE TABLE purchase_line (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    order_id integer NOT NULL REFERENCES purchase_order, material_id integer NOT NULL REFERENCES material,
    quantity numeric(14,3) NOT NULL CHECK (quantity > 0),
    unit_price numeric(14,2) NOT NULL CHECK (unit_price >= 0),
    UNIQUE (order_id, material_id)
);
CREATE TABLE purchase_receipt (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    line_id integer NOT NULL REFERENCES purchase_line,
    received_at timestamptz NOT NULL DEFAULT now(),
    good_quantity numeric(14,3) NOT NULL CHECK (good_quantity >= 0),
    bad_quantity numeric(14,3) NOT NULL CHECK (bad_quantity >= 0),
    warehouse_id integer REFERENCES warehouse, defect_warehouse_id integer REFERENCES warehouse,
    defect_note text,
    CHECK (good_quantity + bad_quantity > 0),
    CHECK ((good_quantity > 0) = (warehouse_id IS NOT NULL)),
    CHECK ((bad_quantity > 0) = (defect_warehouse_id IS NOT NULL)),
    CHECK (bad_quantity = 0 OR nullif(btrim(defect_note),'') IS NOT NULL)
);
CREATE TABLE client (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    name text NOT NULL UNIQUE, contacts text
);
CREATE TABLE production_order (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    client_id integer NOT NULL REFERENCES client,
    route_id integer NOT NULL REFERENCES tech_route,
    quantity integer NOT NULL CHECK (quantity > 0),
    priority text NOT NULL CHECK (priority IN ('Низкий','Обычный','Высокий','Срочный')),
    deadline date NOT NULL,
    status text NOT NULL DEFAULT 'Запланирован' CHECK (status IN
        ('Запланирован','В работе','На контроле качества','Готов к отгрузке','Отгружен',
         'Приостановлен','Отменён','Возврат на доработку')),
    resume_status text CHECK (resume_status IN ('Запланирован','В работе','На контроле качества','Возврат на доработку')),
    CHECK ((status = 'Приостановлен') = (resume_status IS NOT NULL))
);
CREATE TABLE production_stage (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    order_id integer NOT NULL REFERENCES production_order, operation_id integer NOT NULL REFERENCES tech_operation,
    employee_id integer REFERENCES employee, equipment_id integer REFERENCES equipment,
    status text NOT NULL DEFAULT 'Ожидает' CHECK (status IN ('Ожидает','В работе','На проверке','Принят','На доработке')),
    UNIQUE (order_id, operation_id)
);
CREATE TABLE quality_defect (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    stage_id integer NOT NULL REFERENCES production_stage,
    recorded_at timestamptz NOT NULL DEFAULT now(),
    quantity integer NOT NULL CHECK (quantity > 0), description text NOT NULL,
    resolution text, resolved_at timestamptz,
    CHECK ((resolution IS NULL) = (resolved_at IS NULL))
);
CREATE TABLE work_log (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    stage_id integer NOT NULL REFERENCES production_stage, employee_id integer NOT NULL REFERENCES employee,
    worked_on date NOT NULL, minutes integer NOT NULL CHECK (minutes BETWEEN 1 AND 1440)
);
CREATE TABLE equipment_usage_log (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    stage_id integer NOT NULL REFERENCES production_stage, equipment_id integer NOT NULL REFERENCES equipment,
    used_on date NOT NULL, minutes integer NOT NULL CHECK (minutes BETWEEN 1 AND 1440)
);

CREATE INDEX purchase_receipt_line_idx ON purchase_receipt(line_id);
CREATE INDEX quality_defect_stage_idx ON quality_defect(stage_id);
CREATE INDEX work_log_stage_idx ON work_log(stage_id);
CREATE INDEX equipment_usage_log_stage_idx ON equipment_usage_log(stage_id);
COMMIT;
