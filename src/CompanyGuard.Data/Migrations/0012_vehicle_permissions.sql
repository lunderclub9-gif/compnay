-- COMPANY GUARD — 0012_vehicle_permissions
-- Vehicle and equipment permissions. Forward-only.

INSERT INTO permission (id, code, description_fr)
VALUES ('perm-vehicle.read', 'vehicle.read', 'Consulter les véhicules et équipements')
ON CONFLICT (code) DO NOTHING;
INSERT INTO permission (id, code, description_fr)
VALUES ('perm-vehicle.manage', 'vehicle.manage', 'Gérer les véhicules et équipements')
ON CONFLICT (code) DO NOTHING;

-- Managers can view; administrators can manage. Staff can view if the company also adds asset.read.
INSERT INTO role_permission (role_id, permission_id)
SELECT 'role-administrator', id FROM permission WHERE code IN ('vehicle.read', 'vehicle.manage')
ON CONFLICT (role_id, permission_id) DO NOTHING;
INSERT INTO role_permission (role_id, permission_id)
SELECT 'role-manager', id FROM permission WHERE code IN ('vehicle.read')
ON CONFLICT (role_id, permission_id) DO NOTHING;
