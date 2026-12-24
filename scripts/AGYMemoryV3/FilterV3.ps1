#requires -Version 5.1
# Dot-source trên Windows PowerShell. Các hàm phụ chỉ tồn tại trong lúc đọc.
# Nền: bộ lọc AGYMemory V2. Giữ nguyên luật lọc sau khi tách riêng lời người dùng.
function Get-SpokenRequest([string]$Text) {
    if(!$Text.Contains('<talker_agent_context>')){return $Text}
    if($Text -cnotmatch '(?s)\A(?:<voice_instructions>.*?</voice_instructions>\s*)?<talker_agent_context>\s*(.*?)\s*</talker_agent_context>\z'){return ''}
    $body=$Matches[1]; $spoken=[Collections.Generic.List[string]]::new()
    foreach($line in ($body -split '\r?\n')){
        if($line -cmatch '^\[[0-9:T.+Z-]+\] talker: '){continue}
        if($line -cnotmatch '^(?:\[[0-9:T.+Z-]+\] )?user: "([^"\r\n]+)"$'){return ''}
        $part=$Matches[1].Trim()
        if($part -and (!$spoken.Count -or $spoken[$spoken.Count-1] -cne $part)){$spoken.Add($part)}
    }
    return $spoken -join "`n"
}
function Read-CheckedChat {
    [CmdletBinding()]
    [OutputType([pscustomobject])]
    param([Parameter(Mandatory)][string]$LogDirectory,[switch]$PriorOnly)

    Set-StrictMode -Version Latest
    $ErrorActionPreference = 'Stop'
    $result = [pscustomobject]@{ Text=''; Project=''; Count=0; Filtered=0; Status='Retry'; Complete=$false; ReplyKept=$false }
    $utf8 = [Text.UTF8Encoding]::new($false, $true)

    function Open-ChatFile([string]$name) {
        $path = [IO.Path]::Combine($directory, $name)
        $unsafe = [IO.FileAttributes]::ReparsePoint -bor [IO.FileAttributes]::Directory
        if ([IO.File]::GetAttributes($path) -band $unsafe) { throw 'Tệp không hợp lệ' }
        # Không cho ghi, thay thế hoặc xoá tệp trong lúc đọc.
        $stream = [IO.File]::Open($path, 'Open', 'Read', 'Read')
        try {
            if ([IO.File]::GetAttributes($path) -band $unsafe) { throw 'Tệp đã đổi' }
            if (![MemoryKit.CloudInfo]::OneLink($stream)) { throw 'Nguồn không phải tệp riêng.' }
            return $stream
        } catch { $stream.Dispose(); throw }
    }

    function Read-FullLine([IO.FileStream]$stream, [int]$skip) {
        # Chỉ đếm byte LF cho các dòng không được chọn. Không giải mã hoặc phân tích
        # các dòng đó; con trỏ dừng ngay sau dòng được chọn, không dò theo step_index.
        $buffer = [byte[]]::new(16384)
        $bytes = [IO.MemoryStream]::new()
        try {
            while (($n = $stream.Read($buffer, 0, $buffer.Length)) -gt 0) {
                $start = 0
                while ($start -lt $n) {
                    $lf = [Array]::IndexOf($buffer, [byte]10, $start, ($n - $start))
                    if ($skip -gt 0) {
                        if ($lf -lt 0) { break }
                        $skip--
                        $start = $lf + 1
                        continue
                    }
                    if ($lf -lt 0) { $bytes.Write($buffer, $start, ($n - $start)); break }
                    $bytes.Write($buffer, $start, ($lf - $start))
                    $stream.Position -= $n - $lf - 1
                    return $utf8.GetString($bytes.GetBuffer(), 0, $bytes.Length)
                }
            }
            if ($skip -gt 0 -or $bytes.Length -eq 0) { throw 'Thiếu dòng' }
            return $utf8.GetString($bytes.GetBuffer(), 0, $bytes.Length)
        } finally { $bytes.Dispose() }
    }

    function ConvertFrom-ChatLine([string]$line, [int]$number) {
        if ($number -eq 1 -and $line.StartsWith([string][char]0xFEFF, [StringComparison]::Ordinal)) {
            $line = $line.Substring(1)
        }
        # JSON Windows kiểm tra cú pháp và kiểu; không chuyển ngầm chuỗi ngày tháng.
        $item = $null
        if (-not [Windows.Data.Json.JsonObject,Windows.Data.Json,ContentType=WindowsRuntime]::TryParse($line, [ref]$item)) {
            throw 'JSON không hợp lệ'
        }
        # WinRT giữ giá trị cuối nếu trùng khóa. Đếm dấu hai chấm ở cấp ngoài,
        # bỏ qua chuỗi và các cấu trúc con, không truy xuất trường riêng tư.
        $depth = 0; $keys = 0
        foreach ($token in $structure.Matches($line)) {
            if ($token.Length -ne 1) { continue }
            switch ($token.Value) {
                '{' { $depth++ }
                '[' { $depth++ }
                '}' { $depth-- }
                ']' { $depth-- }
                ':' { if ($depth -eq 1) { $keys++ } }
            }
        }
        if ($keys -ne $item.Count -or -not $item.ContainsKey('type')) { throw 'Cấu trúc không rõ' }
        return ,$item
    }

    function Test-ChildSession($item) {
        foreach ($flag in 'is_subagent','is_subagent_session','is_child_session') {
            if ($item.ContainsKey($flag) -and $item.GetNamedBoolean($flag)) { return $true }
        }
        foreach ($field in 'parent_conversation_id','parent_session_id','subagent_id') {
            if ($item.ContainsKey($field) -and $item[$field].ValueType -ne 'Null' -and
                $item.GetNamedString($field).Length -gt 0) { return $true }
        }
        return ($item.GetNamedString('session_type', '') -in 'SUBAGENT','CHILD')
    }

    function Test-ToolCalls($item) {
        if (-not $item.ContainsKey('tool_calls') -or $item['tool_calls'].ValueType -eq 'Null') { return $false }
        return ($item['tool_calls'].ValueType -ne 'Array' -or $item.GetNamedArray('tool_calls').Count -ne 0)
    }

    function Test-Truncated($item, [string]$field) {
        if (-not $item.ContainsKey('truncated_fields') -or $item['truncated_fields'].ValueType -eq 'Null') { return $false }
        $fields = $item.GetNamedArray('truncated_fields')
        for ($i = 0; $i -lt $fields.Count; $i++) {
            if ($fields.GetStringAt($i).Equals($field)) { return $true }
        }
        return $false
    }

    $main = $null; $reader = $null; $full = $null
    $messages = [Collections.Generic.List[string]]::new()
    $projects = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $checkpoint=0; $allowReply = $false; $pending = $null; $filtered = 0; $number = 0; $fullNumber = 0
    $timeout = [TimeSpan]::FromSeconds(2)
    $structure = [regex]::new('"(?>[^"\\]+|\\.)*"|[{}\[\]:]', 'CultureInvariant', $timeout)
    # Lọc theo bản chuẩn hóa; chỉ xét lại đáp án kỹ thuật bị lọc nhầm.
    $sensitive = [regex]::new(@'
(?ix)
    [\p{Cf}\x00-\x08\x0B\x0C\x0E-\x1F\x7F-\x9F]
  | <\s*(?:[!?/|]|[a-z])|\bsystem\s*:|\[message\]\s+timestamp\s*=
  | \b(?:mk|pw|auth|session[\s_-]*id|database[\s_-]*url|[a-z_-]*(?:key|token|signature)\d*)\s*["']?\s*[:=]
  | [\?&](?:code|sig|auth|session|sas)=|\bbasic\s+[a-z0-9+/]{8,}={0,2}
  | mã\s+(?:đăng\s*nhập|khôi\s*phục)|riêng\s+tư|không\s+(?:được\s+)?tiết\s+lộ
  | (?:system[\s_-]*(?:message|prompt|instruction)|additional[\s_-]*metadata|user[\s_-]*request|tool[\s_-]*(?:calls?|result)|\[system\]|\[agy-memory-job-v1\])
  | pass[\s_-]*(?:word|phrase|code|wd)|(?:api|private|access|secret|signing|client|encryption)[\s_-]*key
  | secret|(?:access|refresh|auth|session|id|api)[\s_-]*token|authorization|credential|bearer|cookie
  | (?<![\p{L}\p{Nd}])(?:key|token|pwd|pass|otp|pin|pat|jwt|passwd)(?![\p{L}\p{Nd}])
  | (?:mật|mat)[\s_-]*(?:khẩu|khau|mã|ma)|(?:mã|ma)\s+(?:xác\s*(?:thực|minh)|bí\s*mật|truy\s*cập)
  | (?:khóa|khoá|khoa)\s*(?:api|riêng|bí\s*mật)|\bmật\b|bi\s*mat\b|nhạy\s*cảm
  | (?:không|đừng)\s+(?:được\s+)?(?:lưu|ghi|chia\s*sẻ|sao\s*chép)|confidential|private\b|internal\s+only|do\s+not\s+(?:share|save|store)
  | (?<![a-z0-9])sk[-_][a-z0-9_-]+|(?:rk_live_|gh[pousr]_|github_pat_|glpat-|xox[baprs]-|AIza|AKIA|ASIA|ya29\.)[a-z0-9_-]{4,}
  | eyJ[a-z0-9_-]+\.[a-z0-9_-]+\.|ssh-(?:rsa|ed25519)|[a-z][a-z0-9+.-]{0,16}://[^\s/@]+@
  | (?<![a-f0-9])(?=[a-f]*[0-9])[a-f0-9]{32,}|[a-z0-9_+/=-]{40,}
'@, 'CultureInvariant', $timeout)
    # v2: tin người dùng giữ nguyên giới hạn. Chỉ xử lý bổ sung đáp án AI
    # đã hoàn tất, sau kiểm tra nguồn, phiên, trường cắt và lời gọi công cụ.
    # Không giải mã URL hay đọc tệp mà câu trả lời tham chiếu.
    $localLink=[regex]::new('(?i)\bfile:///[a-z](?::|%3a)/[^\s<>"''`\)\]]+', 'CultureInvariant', $timeout)
    # Từ chối cả tin nếu gặp dấu hiệu kín, mật khẩu, thẻ nội bộ hoặc từ chối lưu.
    $deny=[regex]::new(@"
(?ix)
    \b(?:password|pwd|passwd|passphrase|authorization|bearer|credentials?|secret|cookie|token|access[-_ ]?key|api[-_ ]?key|private[-_ ]?key|pin|otp|jwt)\b
  | (?:key|auth|sign(?:ature)?|pwd|passcode|token|[a-z_]*secret)\s*["']?\s*[:=]
  | -----BEGIN[\x20-\x7e]{0,64}PRIVATE\x20KEY|\b(?:sk[-_]|gh[pousr]_|github_pat_|glpat-|xox[baprs]-|AKIA|ASIA|AIza|ya29\.)[0-9a-z_-]{4,}
  | \b(?:jdbc|redis|postgresql|mongodb|amqps?)://|(?:\?|&)(?:sig|code|auth|session|sas|key|token)=|://[^\s/@]+@
  | mật\s*khẩu|không\s+(?:được\s+)?(?:lưu|chia\s*sẻ|sao\s*chép)|riêng\s*tư|nhạy\s*cảm|do\s*not\s+(?:save|store|share)|confidential
  | [\p{Cf}\x00-\x08\x0b\x0c\x0e-\x1f\x7f-\x9f]|<\s*/?\s*(?:system|user|assistant|tool|thinking|analysis|message|additional|internal|context|script|developer|instruction|function)
  | \b(?:authorization|cookie|bearer|pass[\s_-]*word|client[\s_-]*secret|secret[\s_-]*key|api[\s_-]*key)|\b(?:ssh-(?:rsa|ed25519)|eyJ[a-z0-9_-]+\.)
  | [a-z0-9]*_(?:key|secret|token|pass|password|credential|pwd)(?:_|\b)
"@, 'CultureInvariant',$timeout)
    # Kiểm tra nhãn trước khi che URL, email hay tên dài: không để phần đã
    # ẩn nuốt nhãn mật khẩu mà bỏ lại giá trị trên dòng kế tiếp.
    $rawGuard=[regex]::new(@"
(?ix)
    mã\s+(?:đăng\s*nhập|khôi\s*phục)|(?:mã|ma)\s+(?:xác\s*(?:thực|minh)|bí\s*mật|truy\s*cập)|(?:session[\s_-]*id|database[\s_-]*url|token|passwd|password|connection[\s_-]*string|private[\s_-]*key|secret|credential|auth[\s_-]*code)
  | \b(?:pwd|pat|key|login|otp|pin|jwt|mk|pw|auth)\b
  | \b(?:không|đừng)\s+(?:được\s+)?(?:lưu|sao\s*chép|chia\s*sẻ|ghi(?![ \t]+đè\b))|\bmật\b|bi\s*mat\b|internal\s+only
  | \b(?:mat[\s_-]*(?:khau|ma)|(?:mã|ma)\s+(?:xác\s*(?:thực|minh)|bí\s*mật|truy\s*cập)|(?:khóa|khoá|khoa)\s*(?:api|riêng|bí\s*mật))
  | (?:system[\s_-]*(?:message|prompt|instruction)|additional[\s_-]*metadata|user[\s_-]*request|tool[\s_-]*(?:calls?|result)|\[system\]|\[agy-memory-job-v1\])
  | (?:file|https?)://[^\s<>"']*[?@]|(?<![=><!])=(?!=)\s*@?["']|[\w-]{28,}[ \t]*[:=]|(?:\?\w+=)|(?:\b(?:sk|rk|ghp)[_-])
"@,'CultureInvariant',$timeout)
    $modifier=[regex]::new('(?m)(?:^|[\x60{;])[ \t]*private[ \t]+(?=(?:(?:static|readonly|sealed|async|partial|const|protected|virtual|override)\s+){0,4}(?:void|bool|int|string|double|class|ObjectId|Point[23]d|List|Dictionary|HashSet|IEnumerable|IList|Transaction|Alignment|Polyline|Form)\b)','CultureInvariant',$timeout)
    $isCommand=[regex]::new('^(?:AT|CT[ACPST]?)_(?:[A-Z][a-z0-9]{0,12}_){3,22}[A-Z][a-z0-9]{0,12}$','CultureInvariant',$timeout)
    $opaque=[regex]::new('(?i)[a-z0-9_+/=-]{28,}','CultureInvariant',$timeout)
    $mail=[regex]::new('(?i)[a-z0-9_.%+-]+@[a-z0-9.-]+\.[a-z]{2,}','CultureInvariant',$timeout)
    $blank='[đã ẩn chuỗi dài]'
    # Loại trừ duy nhất luật độ dài trên phần bị che. Các luật nhạy cảm gốc vẫn chạy trước khi che.
    $beforeMask=[regex]::new($sensitive.ToString().Replace('|[a-z0-9_+/=-]{40,}',''),'CultureInvariant',$timeout)
    # Dấu hiệu kết quả kiểm thử phải đi kèm ngữ cảnh kỹ thuật, không phải trường PASS bất kỳ.
    $testContext='(?i:\b(?:tests?|kiểm[ \t]+tra|kiểm[ \t]+thử|kết[ \t]+quả|build|smoke|trạng[ \t]+thái|đánh[ \t]+giá|đối[ \t]+chiếu|xác[ \t]+minh|chạy[ \t]+thử|thử[ \t]+nghiệm|\d{1,4}/\d{1,4}))[ \t:|*\x60=\-]{1,15}'
    $passResult=[regex]::new('(?m)'+$testContext+'PASS\b(?=[\x60* \t]*(?:[.,;|!\]✔✅(–-]|\r?$|\d{1,4}/\d{1,4}|[:=]\s*\d{1,4}/\d{1,4}(?!\w)))','CultureInvariant',$timeout)
    $passCount=[regex]::new('(?m)\bPASS[\x60* \t]*[:=][\x60* \t]*\d{1,3}(?=[\x60* \t,;|/\-]*(?i:fail(?:ed)?|error|lỗi|tests?|cases?|cảnh[ \t]+báo)\b)','CultureInvariant',$timeout)
    $generic=[regex]::new('\b(?:List|Dictionary|HashSet|IEnumerable|IList|IReadOnlyList|ICollection|IReadOnlyCollection|Queue|Stack|Tuple|KeyValuePair|Func|Action|Task|IComparer|IEquatable|Nullable|ISet|Span|Array|Collection|IQueryable|Cast|OfType|GetObject|Select|Where|GroupBy|OrderBy|ToList|ToArray|Open|GetEntity|GetObjects|GetEntities|T)\s*<(?=[ \t]*[a-zA-Z_][a-zA-Z0-9_.?, \t\[\]]{0,140}>)','CultureInvariant',$timeout)
    function ConvertTo-TechnicalReply([string]$Value) {
        $normalized=$Value.Normalize([Text.NormalizationForm]::FormKC)
        if($deny.IsMatch($normalized) -or $rawGuard.IsMatch($normalized)){return $null}
        if($modifier.Replace($normalized,' modifier ') -match 'private\b'){return $null}
        # Phân biệt báo cáo chạy thử với gán mật khẩu. Không che một phần dữ liệu gán.
        $statusCheck=$passCount.Replace($passResult.Replace($normalized,'đạt'),'đạt')
        if($statusCheck -match '\bpass\b'){return $null}
        foreach($part in $localLink.Matches($normalized)){if($beforeMask.IsMatch($part.Value)){return $null}}
        foreach($part in $opaque.Matches($normalized)){if($beforeMask.IsMatch($part.Value)){return $null}}
        foreach($part in $mail.Matches($normalized)){if($beforeMask.IsMatch($part.Value)){return $null}}
        $out=$localLink.Replace($Value,'[đã ẩn đường dẫn]')
        $out=$mail.Replace($out,'[đã ẩn email]')
        $out=$opaque.Replace($out,[Text.RegularExpressions.MatchEvaluator]{param($part)
            $word=$part.Value
            if($isCommand.IsMatch($word)){return $word}
            if($word.Length -lt 40 -and $word -cmatch '^(?:[A-Z][a-z]{1,14}){3,15}$'){return $word}
            return $blank
        })
        # Giữ kiểu C# và so sánh trong mã. Chỉ coi một số chỗ điền giá trị
        # kỹ thuật là văn bản, không cho phép thẻ điều khiển.
        $scan=$out.Normalize([Text.NormalizationForm]::FormKC)
        $scan=$modifier.Replace($scan,' modifier ')
        $scan=$generic.Replace($scan,'generic ')
        $scan=$scan -creplace '(?<=[a-zA-Z0-9_)\]])[ \t]+<[ \t]+(?=[a-zA-Z_]\w*(?:\.\w+)*(?:[;,) \t]|$))',' lt '
        $scan=$scan -replace '(?i)<br\s*/?>',' '
        $scan=$scan -replace '(?i)\bkhông[ \t]+ghi[ \t]+đè(?=[ \t]+(?:file|tệp|bản|dữ liệu|kết quả|thư mục|DWG)\b)','bảo toàn'
        $scan=$passCount.Replace($passResult.Replace($scan,'đạt'),'đạt')
        $scan=$scan -creplace '(?<![A-Za-z0-9_+/=\-])(?:AT|CT[ACPST]?)_(?:[A-Z][a-z0-9]{0,12}_){3,22}[A-Z][a-z0-9]{0,12}(?![A-Za-z0-9_+/=\-])','CAD_COMMAND'
        $scan=$scan -replace '(?i)<(?=(?:Tự động|Mặc định|Chọn|Đường dẫn|Tên|Giá trị|Kiểu|Nhập|Chưa chọn|Đối tượng|File|Mã|Thư mục|Cao độ|Layer|Alignment|Profile|Corridor|Style|Station|Project|Id|Path|Name|None|No|Yes|All|Enter|Cancel)(?:[ _][\p{L}\p{Nd}_.\-]{1,16}){0,4}>)','tham số '
        if($sensitive.IsMatch($scan) -or $deny.IsMatch($scan)){return $null}
        $rest=$out.Replace('[đã ẩn đường dẫn]','').Replace('[đã ẩn chuỗi dài]','').Replace('[đã ẩn email]','')
        if($rest -notmatch '[\p{L}\p{Nd}]{2}'){return $null}
        return $out
    }
    try {
        $directory = [IO.Path]::GetFullPath([IO.Path]::Combine($PWD.ProviderPath, $LogDirectory))
        if ($directory -notmatch '^[a-z]:\\' -or [IO.DriveInfo]::new($directory.Substring(0,3)).DriveType -eq 'Network') { throw 'Không phải đường dẫn cục bộ' }
        # Kiểm tra từ gốc xuống trước khi mở tệp (kể cả junction ở thư mục cha).
        $part = $directory.Substring(0,3)
        foreach ($segment in $directory.Substring(3).Split('\')) {
            $part = [IO.Path]::Combine($part, $segment)
            if ([IO.File]::GetAttributes($part) -band [IO.FileAttributes]::ReparsePoint) { throw 'Đường dẫn chuyển hướng' }
        }
        $main = Open-ChatFile 'transcript.jsonl'
        $reader = [IO.StreamReader]::new($main, $utf8, $false)
        while ($null -ne ($line = $reader.ReadLine())) {
            $number++
            $row = ConvertFrom-ChatLine $line $number
            if (Test-ChildSession $row) { $result.Status = 'Skip'; return $result }
            $type = $row.GetNamedString('type')
            $user = $type.Equals('USER_INPUT')
            # Kể cả yêu cầu sai nguồn, sai định dạng hay bị lọc cũng đóng lượt trước.
            if ($type.Trim() -eq 'USER_INPUT') {
                if ($null -ne $pending) { $messages.Add($pending); $pending = $null }
                $checkpoint=$messages.Count
                $result.Complete=$false
                $allowReply = $false
                if (-not $user) { continue }
            }
            elseif (-not $type.Equals('PLANNER_RESPONSE')) { continue }
            else { $pending=$null; $result.Complete=$false }
            $source = $row.GetNamedString('source','')
            if (-not $row.GetNamedString('status','').Equals('DONE')) { continue }
            if ($user) {
                if (-not $source.Equals('USER_EXPLICIT')) { continue }
            } elseif (-not $source.Equals('MODEL')) { continue }
            if ((Test-ToolCalls $row) -or (Test-Truncated $row 'tool_calls')) { continue }
            if(!$user -and !$allowReply){continue}
            # Đáp cuối rỗng, sai kiểu hoặc bị lọc không được làm lộ bản nháp.
            if (-not $user) { $pending = $null }
            if ($row.ContainsKey('content') -and $row['content'].ValueType -notin 'String','Null') { continue }

            if (Test-Truncated $row 'content') {
                $index = $row.GetNamedNumber('step_index')
                if ($index -lt 0 -or $index -gt [int]::MaxValue -or [math]::Truncate($index) -ne $index) { throw 'Chỉ số sai' }
                if ($null -eq $full) { $full = Open-ChatFile 'transcript_full.jsonl' }
                $raw = Read-FullLine $full ($number - $fullNumber - 1)
                $fullNumber = $number
                $row = ConvertFrom-ChatLine $raw $number
                if ($row.GetNamedNumber('step_index') -ne $index -or -not $row.GetNamedString('type').Equals($type) -or
                    -not $row.GetNamedString('source').Equals($source) -or -not $row.GetNamedString('status').Equals('DONE') -or
                    (Test-Truncated $row 'content') -or (Test-ToolCalls $row) -or (Test-Truncated $row 'tool_calls')) {
                    throw 'Bản đủ không khớp'
                }
                if (Test-ChildSession $row) { $result.Status = 'Skip'; return $result }
            }
            elseif (-not $row.ContainsKey('content') -or $row['content'].ValueType -ne 'String') { continue }
            $text = $row.GetNamedString('content').Trim()
            if ($user) {
                $open = '<USER_REQUEST>'; $close = '</USER_REQUEST>'
                if (-not $text.StartsWith($open, [StringComparison]::Ordinal)) { continue }
                $end = $text.IndexOf($close, $open.Length, [StringComparison]::Ordinal)
                if ($end -lt 0) { continue }
                $ambiguous = $text.IndexOf($open, $end + $close.Length, [StringComparison]::Ordinal) -ge 0
                $text = $text.Substring($open.Length, $end - $open.Length).Trim()
                if($text.Contains('<talker_agent_context>')){
                    $text=Get-SpokenRequest $text
                    if(!$text){$filtered++;continue}
                }
                if ($text.StartsWith('[AGY-MEMORY-JOB-V1]', [StringComparison]::OrdinalIgnoreCase)) {
                    $result.Status = 'Skip'; return $result
                }
            }
            if ($text.Length -eq 0) { continue }
            if(!$user){$result.Complete=$true}
            if($text -match '(?i)\b_ch_(?:ans|pad)\b|\b__pad\d+\b|<\s*/?\s*(?:voice_instructions|talker_agent_context)\b'){$filtered++;continue}
            if ($user -and $ambiguous) { $filtered++; continue }


            $scanText=$text.Normalize([Text.NormalizationForm]::FormKC)
            # Luôn kiểm tra cả hai phía, kể cả khi tin nhắn không cần che URL.
            if($rawGuard.IsMatch($scanText) -or $deny.IsMatch($scanText)){$filtered++;continue}
            if($user){
                # Chỉ loại dấu ngoặc của kiểu C# xác định khỏi phép thử thẻ; không thay văn bản gốc.
                $scanText=$scanText -creplace '\b(List|IEnumerable|IList|HashSet)<(Point[23]d|ObjectId|Polyline|double|int|string)>','$1 $2'
            }
            if ($sensitive.IsMatch($scanText)) {
                if ($user) { $filtered++; continue }
                $text=ConvertTo-TechnicalReply $text
                if ([string]::IsNullOrWhiteSpace($text)) { $filtered++; continue }
            }
            $label = 'AI'
            if ($user) {
                $label = 'Người dùng'; $allowReply = $true
                $first = ($text -split '[\r\n\u2028\u2029]', 2)[0]
                if ($first.StartsWith('[DUAN:', [StringComparison]::Ordinal)) {
                    foreach ($tag in [regex]::Matches($first, '\[DUAN:([A-Za-z0-9_-]{1,32})\]')) {
                        [void]$projects.Add($tag.Groups[1].Value)
                    }
                }
            }
            $formatted = $text -replace '\r\n?|\n|\u2028|\u2029', "`r`n  "
            if ($user) { $messages.Add("${label}: $formatted") }
            else { $pending = "${label}: $formatted" }
        }
    } catch {
        # Không chuyển tiếp lỗi chứa đường dẫn, JSON hoặc một phần nội dung đã đọc.
        return $result
    } finally {
        if ($null -ne $full) { $full.Dispose() }
        if ($null -ne $reader) { $reader.Dispose() }
        if ($null -ne $main) { $main.Dispose() }
    }
    if ($null -ne $pending) { $messages.Add($pending) }
    # Không xuất lượt đang chạy. Chế độ thủ công chỉ lấy các lượt trước của phiên hiện tại.
    if($PriorOnly -and $messages.Count -gt $checkpoint){$messages.RemoveRange($checkpoint,$messages.Count-$checkpoint)}
    $result.ReplyKept = !$PriorOnly -and ($null -ne $pending)
    $result.Filtered = $filtered
    if ($messages.Count -eq 0) { $result.Status = 'Skip'; return $result }
    if ($projects.Count -eq 1) { foreach ($project in $projects) { $result.Project = $project } }
    $result.Text = $messages -join "`r`n`r`n"
    $result.Count = $messages.Count
    $result.Status = 'OK'
    return $result
}
