# Based on https://gist.github.com/sdarwin/ffc5fed82b6128a7549fd6d5696d98a8
# Based on https://gist.github.com/innovia/fbba8259042f71db98ea8d4ad19bd708

# this powershell script is used to create custom kubeconfig based on the provided k8s Service Account (SA) name, its namespace and
# kubeconfig out file name.
# They sould already exist and will be retreived from the current config context
# Normally, after 1.24, $secretName shouldn't exists and you have to create it. And only for testing purposes.
# Please do read
# https://gist.github.com/innovia/fbba8259042f71db98ea8d4ad19bd708?permalink_comment_id=4501051#gistcomment-4501051

$serviceAccountName = ""  # the SA name. i.e. trivy-dashboard-sa
$namespace = ""           # namespace where SA exists. i.e. default
$kubecfgFileName = ""     # a file name. i.e. %TEMP%\custom.kube.config or /tmp/custom.kube.config
$secretName = "$serviceAccountName-secret" # it must exist. change it if you wish

$ErrorActionPreference = "Stop"

if (-not $serviceAccountName -or -not $namespace -or -not $kubecfgFileName) {
    throw "Set `$serviceAccountName, `$namespace and `$kubecfgFileName at the top of the script."
}

function Invoke-Kubectl {
    $out = & kubectl @args
    if ($LASTEXITCODE -ne 0) { throw "kubectl $($args -join " ") failed (exit code $LASTEXITCODE)" }
    $out
}

$secretObj = (Invoke-Kubectl get secret --namespace $namespace $secretName -o json) -join "`n" | ConvertFrom-Json
$caCrt = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($secretObj.data.'ca.crt'))
$token = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($secretObj.data.token))

$kubecConfigObj = (Invoke-Kubectl config view -o json) -join "`n" | ConvertFrom-Json
$clusterName = @($kubecConfigObj.contexts).Where({$_.name -eq $kubecConfigObj.'current-context'},'First').context.cluster
$endpoint = @($kubecConfigObj.clusters).Where({$_.name -eq $clusterName},'First').cluster.server

$caCrtFile = [IO.Path]::Combine([System.IO.Path]::GetTempPath(), "ca.crt")
try {
    # ASCII (PEM): Out-File defaults to UTF-16 on Windows PowerShell 5.1, which kubectl cannot parse
    $caCrt | Out-File -FilePath $caCrtFile -Encoding ascii

    $ctxName = "$serviceAccountName-$namespace-$clusterName"
    Invoke-Kubectl config set-cluster "$clusterName" --kubeconfig="$kubecfgFileName" --server="$endpoint" --certificate-authority="$caCrtFile" --embed-certs=true
    Invoke-Kubectl config set-credentials "$ctxName" --kubeconfig="$kubecfgFileName" --token="$token"
    Invoke-Kubectl config set-context "$ctxName" --kubeconfig="$kubecfgFileName" --cluster="$clusterName" --user="$ctxName" --namespace="$namespace"
    Invoke-Kubectl config use-context "$ctxName" --kubeconfig="$kubecfgFileName"
}
finally {
    Remove-Item -Path $caCrtFile -Force -ErrorAction SilentlyContinue
}
