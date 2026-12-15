using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Godot;

internal static partial class SpinBoxFormatting
{
    [GeneratedRegex(@"%([-+0]*)(\d{0,4})(?:\.(\d{1,3}))?([%sdoxXf])",RegexOptions.CultureInvariant)]
    private static partial Regex Specifier();

    internal static string Fixed(double number, int precision)
    {
        // .NET rounds exact halfway cases to even. In a binary double, multiplying
        // by 2^precision is exact. The remaining 5^precision is odd, so this
        // detects decimal ties without creating false ties such as 2.675 at F2.
        if (precision <= 15 && Math.Abs(Math.ScaleB(number, precision) % 1) == .5)
            number = Math.Round(number, precision, MidpointRounding.AwayFromZero);
        return number.ToString("F" + precision, CultureInfo.InvariantCulture);
    }

    internal static string Apply(string format,string plural,string value,double number)
    {
        bool useText=format.Contains("%s",StringComparison.Ordinal);
        if(useText&&plural.Length!=0&&!plural.Contains("%s",StringComparison.Ordinal))return "<Invalid>";
        var result=new StringBuilder();
        bool used=false;
        for(int start=0;start<format.Length;)
        {
            int at=format.IndexOf('%',start);
            if(at<0){result.Append(format.AsSpan(start));break;}
            result.Append(format.AsSpan(start,at-start));
            var spec=Specifier().Match(format,at);
            if(!spec.Success||spec.Index!=at)return "<Invalid>";
            start=at+spec.Length;
            if(spec.Value=="%%"){result.Append('%');continue;}
            if(used)return "<Invalid>";
            used=true;
            string flags=spec.Groups[1].Value;
            int width=spec.Groups[2].Length>0?int.Parse(spec.Groups[2].Value,CultureInfo.InvariantCulture):0;
            int precision=spec.Groups[3].Length>0?int.Parse(spec.Groups[3].Value,CultureInfo.InvariantCulture):6;
            char kind=spec.Groups[4].Value[0];
            if(width>1024||precision>99||(kind=='s')!=useText)return "<Invalid>";
            string payload;
            string sign="";
            if(useText)payload=value;
            else
            {
                sign=number<0?"-":flags.Contains('+')?"+":"";
                double magnitude=Math.Abs(number);
                if(kind=='f')payload=Fixed(magnitude, precision);
                else
                {
                    if(magnitude>=9223372036854775808d)return "<Invalid>";
                    long integer=(long)magnitude;
                    payload=kind switch
                    {
                        'd'=>integer.ToString(CultureInfo.InvariantCulture),
                        'o'=>Convert.ToString(integer,8),
                        'x'=>integer.ToString("x",CultureInfo.InvariantCulture),
                        'X'=>integer.ToString("X",CultureInfo.InvariantCulture),
                        _=>""
                    };
                    if(payload.Length==0)return "<Invalid>";
                }
            }
            int padding=Math.Max(0,width-sign.Length-payload.Length);
            if(flags.Contains('-'))result.Append(sign).Append(payload).Append(' ',padding);
            else if(flags.Contains('0')&&!useText)result.Append(sign).Append('0',padding).Append(payload);
            else result.Append(' ',padding).Append(sign).Append(payload);
        }
        return used?result.ToString():"<Invalid>";
    }
}
