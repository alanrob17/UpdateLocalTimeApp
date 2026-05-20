using System;
using System.Collections.Generic;
using System.Data;
using System.Text;

namespace UpdateLocalTime.Data
{
    public interface IDbConnectionFactory
    {
        IDbConnection CreateConnection();
    }
}
