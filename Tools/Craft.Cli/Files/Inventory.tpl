[
  { "Name": "Category", "Fields": [{ "Name": "Name", "Unique": true }] },
  { "Name": "Supplier", "Fields": [{ "Name": "Name", "Unique": true }, { "Name": "Contact", "Required": false }] },
  { "Name": "Warehouse", "Fields": [{ "Name": "Name", "Unique": true }] },
  { "Name": "Product", "Fields": [
    { "Name": "Sku", "Unique": true, "Length": 32 },
    { "Name": "Name" },
    { "Name": "Category", "Target": "Category" },
    { "Name": "Suppliers", "Target": "Supplier", "Many": true }
  ] },
  { "Name": "StockTransaction", "Balance": "Quantity", "Fields": [
    { "Name": "Reference", "Unique": true },
    { "Name": "Product", "Target": "Product" },
    { "Name": "Warehouse", "Target": "Warehouse" },
    { "Name": "Quantity", "Minimum": -1000000, "Maximum": 1000000 }
  ] }
]
