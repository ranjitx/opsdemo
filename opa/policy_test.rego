package httpapi.authz_test

import rego.v1

import data.httpapi.authz

user(method, path, scope, role) := {
	"method": method, "path": path, "scope": scope, "client_id": "", "account_id": "",
	"user": {"sub": "u1", "roles": [role], "scope": scope},
}

service := {
	"method": "POST", "path": "/api/inventory/reserve/1", "scope": "inventory.internal",
	"client_id": "microservice-a-client", "account_id": "acct-1001",
	"user": {"sub": "microservice-a-client", "roles": [], "scope": "inventory.internal"},
}

both := "orders.access inventory.access"

test_orders_only_post if authz.allow with input as user("POST", "/api/orders", "orders.access", "Writer")

test_orders_only_no_inventory if not authz.allow with input as user("GET", "/api/inventory", "orders.access", "Writer")

test_reader_get_orders if authz.allow with input as user("GET", "/api/orders", both, "Reader")

test_reader_get_inventory if authz.allow with input as user("GET", "/api/inventory/1", both, "Reader")

test_reader_no_write if not authz.allow with input as user("POST", "/api/orders", both, "Reader")

test_lookalike_scope if not authz.allow with input as user("GET", "/api/orders", "orders.access.fake", "Reader")

test_user_cannot_reserve if not authz.allow with input as user("POST", "/api/inventory/reserve/1", both, "Writer")

test_case_bypass if not authz.allow with input as user("POST", "/API/Inventory/Reserve/1", both, "Writer")

test_service_reserve if authz.allow with input as service

test_service_needs_account if not authz.allow with input as object.union(service, {"account_id": " "})

test_wrong_client if not authz.allow with input as object.union(service, {"client_id": "other"})

test_service_no_other_path if not authz.allow with input as object.union(service, {"path": "/api/inventory"})
