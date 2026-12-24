#requires -Version 5.1
# Dữ liệu giả. Không gọi agentapi, không đọc nhật ký hoặc ghi bản lưu.
$ErrorActionPreference='Stop'
. "$PSScriptRoot\Core.ps1"
function Expect($Expected,$Actual){
    if($Expected -cne $Actual){throw "Không đạt: mong đợi mã $Expected"}
    "OK: $Expected"
}
function Diagnose($Action){
    try { & $Action; return 'Verified' }
    catch { return (Get-IdentityFailure $_) }
}
if(!(Get-Command Get-IdentityFailure -CommandType Function -ErrorAction SilentlyContinue)){throw 'Thiếu mã nguyên nhân khi xác minh thất bại.'}
$scope=[pscustomobject]@{Workspace='C:\Unit\Autocad 2026_API';Version=2;ProjectId=[guid]::NewGuid().ToString()}
$id=[guid]::NewGuid().ToString()
$meta=[pscustomobject]@{projectId=$scope.ProjectId;rootConversationId=$id;nestingDepth=0;workspaces=@(@{workspaceFolderAbsoluteUri='file:///C:/Unit/Autocad%202026_API'})}
Expect 'Verified' (Diagnose {Assert-IdentityScope $meta $id $scope})
$meta.projectId=[guid]::NewGuid().ToString()
Expect 'ProjectMismatch' (Diagnose {Assert-IdentityScope $meta $id $scope})
$meta.projectId=$scope.ProjectId; $meta.nestingDepth=1
Expect 'ChildSession' (Diagnose {Assert-IdentityScope $meta $id $scope})
$meta.nestingDepth=0; $meta.rootConversationId=[guid]::NewGuid().ToString()
Expect 'RootMismatch' (Diagnose {Assert-IdentityScope $meta $id $scope})
$meta.rootConversationId=$id; $meta.workspaces[0].workspaceFolderAbsoluteUri='file:///C:/Else/Autocad%202026_API'
Expect 'WorkspaceMismatch' (Diagnose {Assert-IdentityScope $meta $id $scope})
$meta.workspaces=@()
Expect 'WorkspaceCount' (Diagnose {Assert-IdentityScope $meta $id $scope})
Expect 'InvalidId' (Diagnose {Assert-Session ([pscustomobject]@{Scope=$scope}) 'invalid'})
Expect 'CliFailed' (Diagnose {$null=ConvertFrom-IdentityResult 'DO_NOT_LOG_THIS' 4})
Expect 'EmptyResponse' (Diagnose {$null=ConvertFrom-IdentityResult '' 0})
Expect 'InvalidJson' (Diagnose {$null=ConvertFrom-IdentityResult '{bad:DO_NOT_LOG_THIS' 0})
Expect 'MissingMetadata' (Diagnose {$null=ConvertFrom-IdentityResult '{}' 0})
Expect 'Unknown' (Diagnose {throw 'DO_NOT_LOG_THIS'})
Expect 'Unknown' (Diagnose {throw 'AGY3:DO_NOT_LOG_THIS'})
$valid=@{response=@{conversationMetadata=@{metadata=@{rootConversationId=$id}}}} | ConvertTo-Json -Depth 6 -Compress
if((ConvertFrom-IdentityResult $valid 0).rootConversationId -cne $id){throw 'Không nhận diện được phản hồi hợp lệ.'}
'OK: Phản hồi hợp lệ'
Expect 'CliContext' (Get-MetadataErrorCode 'required environment variable DO_NOT_LOG_THIS')
Expect 'CliDenied' (Get-MetadataErrorCode 'Permission denied: DO_NOT_LOG_THIS')
Expect 'CliFailed' (Get-MetadataErrorCode 'Other reason: DO_NOT_LOG_THIS')
Expect 'InvalidJson' (Diagnose {$null=ConvertFrom-IdentityResult ('['+$valid+']') 0})
Expect 'MissingMetadata' (Diagnose {$null=ConvertFrom-IdentityResult '{"response":{"conversationMetadata":{"metadata":[]}}}' 0})
Expect 'InvalidId' (Diagnose {$null=Read-SessionMetadata 'no-id'})
$meta.nestingDepth=$null
Expect 'DepthMissing' (Diagnose {Assert-IdentityScope $meta $id $scope})
$meta.projectId=$null
Expect 'ProjectMissing' (Diagnose {Assert-IdentityScope $meta $id $scope})
$ctx=@{HasSession=$true;HasProject=$false;lastUserInput='DO_NOT_LOG_THIS'}
$faux=@{Messages=2;ReplyKept=$true;Filtered=0;File='v00000001.txt';Text='DO_NOT_LOG_THIS'}
foreach($stage in 'Failed:Identity','Failed:IdentityRecheck','Saved','Unchanged','Failed:Snapshot'){
    $report=New-StopReport $stage 'CliContext' $ctx $faux
    $body=ConvertTo-Json $report -Compress
    if($body -match 'DO_NOT_LOG_THIS' -or $report.Version -ne '3.0.1'){throw 'Báo cáo sai phạm vi.'}
    if($stage -like 'Failed:Identity*'){
        if($report.Reason -ne 'CliContext' -or !$report.HasSession -or $report.HasProject -or $report.File){throw 'Thiếu nguyên nhân.'}
    }elseif($report.Reason){throw 'Gán nhầm nguyên nhân.'}
    Expect $stage $report.Status
}
