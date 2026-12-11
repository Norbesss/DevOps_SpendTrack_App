output "namespaces" {
  value = { for key, ns in kubernetes_namespace_v1.spendtrack : key => ns.metadata[0].name }
}
