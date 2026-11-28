using FinerNebula;
using FinerNebula.Scripts.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace FinerNebula.Scripts.Logging;

public interface ILogger
{
    public void Info(string message);
    public void Warn(string message);
    public void Error(string message);
}
