# System resources experiment

Scope: yunna / answer scoring. This isolated executable links the production AnswerScoringService source. It does not access quizapp.db.

Build: dotnet build experiments/SystemResources/SystemResources.csproj -c Release

Run the receiver: dotnet experiments/SystemResources/bin/Release/net8.0/SystemResources.dll receive 39173
Run the sender in a second terminal: dotnet experiments/SystemResources/bin/Release/net8.0/SystemResources.dll send 39173 <input.json> 3000 3 --split
File input: {"Correct":[11,12],"Selected":[12,11],"Points":15}
File checks: dotnet experiments/SystemResources/bin/Release/net8.0/SystemResources.dll verify-files <temporary-directory>

Contract: loopback TCP, 4-byte big-endian positive body length, UTF-8 JSON body, maximum 65536 bytes. ReadExactly handles partial reads. EOF before a new header is normal; EOF within a frame is an error. A read/write timeout of 5 seconds is an error, not proof of non-execution. No automatic retry. Receiver owns listening/accepted sockets; sender owns its TcpClient and stream. File adapter owns the exclusive read-only FileStream, including exceptional exits. No output file or partial score is published on failure.

Pre-run expectations: three split frames produce three identical 15-point results and EOF; incomplete header/body produces EndOfStreamException; oversized header produces InvalidDataException before body allocation; receiver reset eventually produces an IOException on sender (TCP may accept initial buffered writes); missing file produces FileNotFoundException; malformed JSON produces JsonException; early cancellation produces OperationCanceledException. Existing input files can be reopened exclusively after each file check, within the same process.

CR-001 proposal: allow the scoring experiment to receive synthetic inputs from a bounded local JSON file and exchange results between processes. The pure production scoring contract remains unchanged. Author: yunna. Teacher approval of this new proposal has not been recorded. Previous reports were approved but contain no identifiable CR-001 text.
