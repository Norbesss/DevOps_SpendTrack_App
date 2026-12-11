locals {
  environments = {
    dev  = { cpu = "500m", memory = "768Mi" }
    prod = { cpu = "1500m", memory = "2Gi" }
  }
}

resource "kubernetes_namespace_v1" "spendtrack" {
  for_each = local.environments
  metadata {
    name = "spendtrack-${each.key}"
    labels = {
      "app.kubernetes.io/part-of" = "spendtrack"
      environment                 = each.key
    }
  }
}

resource "kubernetes_resource_quota_v1" "spendtrack" {
  for_each = local.environments
  metadata {
    name      = "spendtrack-quota"
    namespace = kubernetes_namespace_v1.spendtrack[each.key].metadata[0].name
  }
  spec {
    hard = {
      "requests.cpu"    = each.value.cpu
      "requests.memory" = each.value.memory
      "pods"            = each.key == "dev" ? "10" : "15"
    }
  }
}
