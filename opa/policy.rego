package httpapi.authz

import rego.v1

default allow := false

path := lower(input.path)

scopes := {s | some s in split(input.scope, " "); s != ""}

is_orders if path == "/api/orders"

is_orders if startswith(path, "/api/orders/")

is_inventory if path == "/api/inventory"

is_inventory if startswith(path, "/api/inventory/")

is_reserve if path == "/api/inventory/reserve"

is_reserve if startswith(path, "/api/inventory/reserve/")

# Which scope a direct user request needs
required_scope := "orders.access" if is_orders

required_scope := "inventory.access" if {
	is_inventory
	not is_reserve
}

role_permits if {
	input.method == "GET"
	some role in input.user.roles
	role in {"Reader", "Writer"}
}

role_permits if {
	input.method in {"POST", "PUT", "DELETE"}
	"Writer" in input.user.roles
}

# Users
allow if {
	input.client_id == ""
	input.user.sub != ""
	required_scope in scopes
	role_permits
}

# Service to service
allow if {
	input.method == "POST"
	startswith(path, "/api/inventory/reserve/")
	input.client_id == "microservice-a-client"
	"inventory.internal" in scopes
	trim_space(input.account_id) != ""
}
