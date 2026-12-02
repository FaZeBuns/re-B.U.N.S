    void Run()
    {
        var sw = Stopwatch.StartNew();
        while (!_stop)
        {
            try
            {
                var st = Evaluate();
                if (st != OverlayState.Scanning)
                {
                    State = st;
                    Idle();
                    _stopEvt.Wait(200);
                    continue;
                }

                long t0 = sw.ElapsedTicks;
                long now = Environment.TickCount64;
                if (now >= _nextResolve || _target.IsEmpty)
                {
                    TryResolveTarget(out var tgt, out var desc);
                    lock (_sync) { _target = tgt; _targetDesc = desc; }
                    _nextResolve = now + 1000; // re-resolve ~1/s, not per frame
                }
                if (_target.Width < 64 || _target.Height < 64)
                {
                    State = OverlayState.NoTarget;
                    Idle();
                    _stopEvt.Wait(250);
                    continue;
                }

                if (_reload) { _reload = false; lock (_sync) LoadTemplates(); }
                ScanOnce(now);
                _failures = 0;
                _error = null;
                State = OverlayState.Scanning;

                double ms = (sw.ElapsedTicks - t0) * 1000.0 / Stopwatch.Frequency;
                AvgScanMs = AvgScanMs == 0 ? ms : AvgScanMs * 0.9 + ms * 0.1;
                _winScans++;
                long el = Environment.TickCount64 - _winStart;
                if (el >= 1000)
                {
                    ScansPerSec = _winScans * 1000.0 / el;
                    _winScans = 0; _winStart = Environment.TickCount64;
                }
                long nextFull = t0 + (long)((BudgetMs) * Stopwatch.Frequency / 1000.0);
                long rest = (nextFull - sw.ElapsedTicks) * 1000 / Stopwatch.Frequency;
                if (rest > 0) _stopEvt.Wait((int)rest);
            }
            catch (Exception ex)
            {
                _failures++;
                _error = ex.Message;
                if (_failures <= 3 || _failures % 50 == 0) PromptLog.Write($"Scan failed ({_failures}x)", ex);
                if (_failures >= 3) State = OverlayState.Error;
                if (_failures % 3 == 0) lock (_sync) DisposeBuffers();
                _stopEvt.Wait((int)Math.Min(2000, 250 * _failures));
            }
        }
    }
