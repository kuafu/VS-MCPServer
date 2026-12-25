using System;
using CodingWithCalvin.MCPServer.Services;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Debugger.Interop;
using Microsoft.VisualStudio.Shell.Interop;
using Xunit;

namespace CodingWithCalvin.MCPServer.Tests;

public class DebuggerExceptionTests
{
    [Fact]
    public void ExceptionEvent_ReportsNameCodeAndDescription()
    {
        var service = new DebuggerPerformanceCounterService(new NoServices());

        Raise(service, new FakeExceptionEvent("0xC0000005", 0xC0000005, "write access violation.\r\n"));

        var exception = service.LastException;
        Assert.NotNull(exception);
        Assert.Equal("0xC0000005", exception!.Name);
        Assert.Equal("0xC0000005", exception.Code);
        Assert.Equal("write access violation.", exception.Description);
    }

    [Fact]
    public void ExceptionEvent_WithoutCode_ReportsNullCode()
    {
        var service = new DebuggerPerformanceCounterService(new NoServices());

        Raise(service, new FakeExceptionEvent("std::runtime_error", 0, null));

        Assert.Equal("std::runtime_error", service.LastException!.Name);
        Assert.Null(service.LastException.Code);
        Assert.Equal(string.Empty, service.LastException.Description);
    }

    [Fact]
    public void Exception_SurvivesBreakAndIsClearedWhenExecutionResumes()
    {
        var service = new DebuggerPerformanceCounterService(new NoServices());
        Raise(service, new FakeExceptionEvent("EmbeddedBreakpoint", 0x80000003, "A breakpoint instruction"));

        service.OnModeChange(DBGMODE.DBGMODE_Break);
        Assert.NotNull(service.LastException);

        service.OnModeChange(DBGMODE.DBGMODE_Run);
        Assert.Null(service.LastException);
    }

    [Fact]
    public void ExceptionEvent_ThatCannotBeRead_ReplacesTheEarlierException()
    {
        var service = new DebuggerPerformanceCounterService(new NoServices());
        Raise(service, new FakeExceptionEvent("0xC0000005", 0xC0000005, "first"));

        Raise(service, new FakeExceptionEvent("unreadable", 1, "second", VSConstants.E_FAIL));

        Assert.Null(service.LastException);
    }

    private static void Raise(DebuggerPerformanceCounterService service, FakeExceptionEvent exceptionEvent)
    {
        var eventId = typeof(IDebugExceptionEvent2).GUID;
        Assert.Equal(VSConstants.S_OK, service.Event(null!, null!, null!, null!, exceptionEvent, ref eventId, 0));
    }

    private sealed class NoServices : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }

    private sealed class FakeExceptionEvent : IDebugEvent2, IDebugExceptionEvent2
    {
        private readonly string _name;
        private readonly uint _code;
        private readonly string? _description;
        private readonly int _result;

        public FakeExceptionEvent(string name, uint code, string? description, int result = VSConstants.S_OK)
        {
            _name = name;
            _code = code;
            _description = description;
            _result = result;
        }

        public int GetAttributes(out uint pdwAttrib)
        {
            pdwAttrib = 0;
            return VSConstants.S_OK;
        }

        public int GetException(EXCEPTION_INFO[] pExceptionInfo)
        {
            pExceptionInfo[0].bstrExceptionName = _name;
            pExceptionInfo[0].dwCode = _code;
            return _result;
        }

        public int GetExceptionDescription(out string pbstrDescription)
        {
            pbstrDescription = _description!;
            return VSConstants.S_OK;
        }

        public int CanPassToDebuggee() => VSConstants.S_OK;

        public int PassToDebuggee(int fPass) => VSConstants.S_OK;
    }
}
