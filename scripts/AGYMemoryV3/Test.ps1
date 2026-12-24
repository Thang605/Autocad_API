#requires -Version 5.1
$ErrorActionPreference='Stop'
function Check($Pass,$What){if(!$Pass){throw "FAIL: $What"}; "OK: $What"}
Check (Test-Path "$PSScriptRoot\Core.ps1") 'Core.ps1'
. "$PSScriptRoot\Core.ps1"
. "$PSScriptRoot\Catalog.ps1"
$cfg=Get-LocalConfig
$dir=Join-Path $env:TEMP ('agy-test-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($dir)
try {
    Assert-MemoryLocalPath $dir
    $project=[guid]::NewGuid().ToString()
    $id=[guid]::NewGuid().ToString()
    $scope=[pscustomobject]@{Workspace='C:\X\Autocad 2026_API';Version=2;ProjectId=$project}
    $identity=[pscustomobject]@{projectId=$project;rootConversationId=$id;nestingDepth=0;workspaces=@(@{workspaceFolderAbsoluteUri='file:///C:/X/Autocad%202026_API'})}
    Check (Test-AutocadScope $identity $id $scope) 'Phiên chính hợp lệ'
    $identity.nestingDepth=1
    Check (!(Test-AutocadScope $identity $id $scope)) 'Từ chối phiên con'
    $identity.nestingDepth=0; $identity.projectId=[guid]::NewGuid().ToString()
    Check (!(Test-AutocadScope $identity $id $scope)) 'Từ chối sai mã dự án'
    $identity.projectId=$project
    $row=@{source='USER_EXPLICIT';status='DONE';type='USER_INPUT';content='<USER_REQUEST>Bố trí A3</USER_REQUEST>'}
    $reply=@{source='MODEL';status='DONE';type='PLANNER_RESPONSE';content='Đã bố trí xong.'}
    $tool=@{source='MODEL';status='DONE';type='PLANNER_RESPONSE';content='bản nháp';tool_calls=@(@{name='dummy'})}
    $bad=@{source='USER_EXPLICIT';status='DONE';type='USER_INPUT';content='<USER_REQUEST>password: DEF_UNUSED</USER_REQUEST>'}
    $fake=@{source='MODEL';status='DONE';type='PLANNER_RESPONSE';content='không được lưu'}
    $file=Join-Path $dir 'transcript.jsonl'
    function Fixture($Rows){[IO.File]::WriteAllLines($file,[string[]]@($Rows|%{$_|ConvertTo-Json -Depth 5 -Compress}),[Text.Encoding]::UTF8)}
    Fixture @($row,$tool,$reply,$bad,$fake)
    $chat=Read-CheckedChat $dir
    Check ($chat.Text -ceq "Người dùng: Bố trí A3`r`n`r`nAI: Đã bố trí xong.") 'Chỉ giữ câu và đáp cuối an toàn'
    Fixture @($row,$tool)
    Check (!(Read-CheckedChat $dir).Complete) 'Bỏ lượt công cụ chưa hoàn tất'
    Fixture @($row,$reply)
    Check (Read-CheckedChat $dir).Complete 'Đáp cuối đã ghi'
    $voice=@{source='USER_EXPLICIT';status='DONE';type='USER_INPUT';content="<USER_REQUEST><voice_instructions>KHONG_CHEP</voice_instructions><talker_agent_context>`n[2026-12-24T08:11:38-08:00] user: `"In A3`"`nuser: `"In A3`"`n[2026-12-24T08:11:39-08:00] talker: `"lời tạm`"`n</talker_agent_context></USER_REQUEST>"}
    Fixture @($voice,$reply,$row,$tool)
    $prev=Read-CheckedChat $dir -PriorOnly
    Check ($prev.Text -ceq "Người dùng: In A3`r`n`r`nAI: Đã bố trí xong.") 'Giọng nói: không có hướng dẫn, lời tạm hay lượt dở'
    $voice.content=$voice.content.Replace('In A3','password: FAKE_PASSWORD')
    Fixture @($voice,$reply)
    Check ((Read-CheckedChat $dir).Status -eq 'Skip') 'Lời nói cũng qua lọc'
    $code=@{source='USER_EXPLICIT';status='DONE';type='USER_INPUT';content='<USER_REQUEST>Vẽ List<Point3d> trong C#</USER_REQUEST>'}
    Fixture @($code,$reply)
    $keep=(Read-CheckedChat $dir).Count -eq 2
    $empty=@{source='MODEL';status='DONE';type='PLANNER_RESPONSE';content=''}
    Fixture @($row,$empty)
    $pending=!(Read-CheckedChat $dir).Complete
    $auth=@{source='USER_EXPLICIT';status='DONE';type='USER_INPUT';content='<USER_REQUEST>auth code: 123456</USER_REQUEST>'}
    Fixture @($auth,$reply)
    $noAuth=(Read-CheckedChat $dir).Status -eq 'Skip'
    $masked=@{source='MODEL';status='DONE';type='PLANNER_RESPONSE';content='auth code: 123456'}
    Fixture @($row,$reply,$masked)
    $onlyRequest=Read-CheckedChat $dir
    $noReply=$onlyRequest.Count -eq 1 -and !$onlyRequest.ReplyKept -and $onlyRequest.Filtered -eq 1
    "C#=$keep Empty=$pending Auth=$noAuth LastReply=$noReply"
    Check ($keep -and $pending -and $noAuth -and $noReply) 'Bảo vệ mã xác thực hai chiều, đáp rỗng và tên kiểu C#'
    Fixture @($row,$reply,$tool)
    $draft=Read-CheckedChat $dir
    Check (!$draft.Complete -and !$draft.ReplyKept -and $draft.Count -eq 1) 'Không giữ lời nháp trước lệnh công cụ'
    Fixture @($row,$reply)
    Check ((Read-CheckedChat $dir).ReplyKept) 'Nhận biết đáp cuối được lưu'
    $pcs=@('PC-111111111111','PC-222222222222','PC-333333333333')
    $root=Join-Path $dir '00_AI_MEMORY\Autocad_2026_API'
    $text=$chat.Text
    foreach($p in $pcs){
        $a=Save-ChatSnapshot $dir 'Autocad_2026_API' $p $id $text
        Publish-Receipt $a.Path $p $id $project $text
        $b=Save-ChatSnapshot $dir 'Autocad_2026_API' $p $id $text
        Check (!$b.Changed) 'Lặp không tạo phiên bản'
        Publish-Receipt $b.Path $p $id $project $text
    }
    $new=$text+' Lần hai.'
    $c=Save-ChatSnapshot $dir 'Autocad_2026_API' $pcs[0] $id $new
    Publish-Receipt $c.Path $pcs[0] $id $project $new
    $uncertified=Save-ChatSnapshot $dir 'Autocad_2026_API' $pcs[1] $id ($text+' cũ')
    Check (Test-OldSnapshot $a.Path ($text+"`r`n`r`nNgười dùng: tiếp")) 'Bản cũ khớp đoạn đầu, đủ ranh giới tin nhắn'
    Check (!(Test-OldSnapshot $a.Path ($text+' đang viết'))) 'Không nhận đoạn dở'
    Check (!(Test-OldSnapshot $uncertified.Path $text)) 'Không nhận tệp khác nguồn'
    $result=Merge-Catalog $root $pcs[0]
    Check ($result.Devices -eq 3 -and $result.Versions -eq 4 -and $result.Unique -eq 2 -and $result.Pending -eq 1) 'Ba máy: gộp bản giống, giữ bản khác, bỏ bản chưa xác nhận'
    $again=Merge-Catalog $root $pcs[0]
    Check (!$again.Changed -and $again.Path -eq $result.Path) 'Gom lặp không sinh bản trùng'
    $page=[IO.File]::ReadAllText($again.Path)
    Check ($page.Contains('v00000002.txt') -and !$page.Contains('Bố trí A3')) 'Mục lục có liên kết, không chép lời chat'
    [IO.File]::AppendAllText($c.Path,'abc')
    $broken=Merge-Catalog $root $pcs[0]
    Check ($broken.Invalid -eq 1 -and $broken.Unique -eq 1) 'Loại tệp không còn đúng mã kiểm tra'
    Check ([IO.File]::Exists($uncertified.Path)) 'Giữ nguyên bản cũ'
} finally {if($dir -and (Split-Path $dir -Leaf) -match '^agy-test-[0-9a-f]{32}$'){[IO.Directory]::Delete($dir,$true)}}
