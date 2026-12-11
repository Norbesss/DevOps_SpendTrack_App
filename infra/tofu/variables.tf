variable "context" {
  type    = string
  default = "kind-spendtrack"
  validation {
    condition     = var.context == "kind-spendtrack"
    error_message = "Only the dedicated kind-spendtrack context is permitted."
  }
}
