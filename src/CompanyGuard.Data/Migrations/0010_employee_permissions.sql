-- COMPANY GUARD — 0010_employee_permissions
-- Employee permissions and role linkage. Forward-only.

INSERT INTO permission (id, code, description_fr)
VALUES ('perm-employee.read', 'employee.read', 'Consulter les employés')
ON CONFLICT (code) DO NOTHING;
INSERT INTO permission (id, code, description_fr)
VALUES ('perm-employee.manage', 'employee.manage', 'Gérer les employés')
ON CONFLICT (code) DO NOTHING;
INSERT INTO permission (id, code, description_fr)
VALUES ('perm-employee.list', 'employee.list', 'Lister les employés')
ON CONFLICT (code) DO NOTHING;
INSERT INTO permission (id, code, description_fr)
VALUES ('perm-employee.search', 'employee.search', 'Rechercher les employés')
ON CONFLICT (code) DO NOTHING;
INSERT INTO permission (id, code, description_fr)
VALUES ('perm-employee.deactivate', 'employee.deactivate', 'Désactiver un employé')
ON CONFLICT (code) DO NOTHING;
INSERT INTO permission (id, code, description_fr)
VALUES ('perm-employee.reactivate', 'employee.reactivate', 'Réactiver un employé')
ON CONFLICT (code) DO NOTHING;

-- Only the administrator role can manage employees in V1.0.
INSERT INTO role_permission (role_id, permission_id)
SELECT 'role-administrator', id FROM permission WHERE code IN (
    'employee.read', 'employee.manage', 'employee.list', 'employee.search',
    'employee.deactivate', 'employee.reactivate'
)
ON CONFLICT (role_id, permission_id) DO NOTHING;
