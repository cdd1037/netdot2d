namespace Godot;

public sealed partial class Image
{
    public enum Interpolation { Nearest,Bilinear,Cubic,Trilinear,Lanczos }
    public void Resize(int width,int height,Interpolation interpolation=Interpolation.Bilinear)
    {
        if(IsEmpty())throw new InvalidOperationException("Empty image");
        if(width is <1 or >4096||height is <1 or >4096)throw new ArgumentOutOfRangeException(nameof(width));
        if(width==_width&&height==_height)return;
        if(interpolation is not (Interpolation.Nearest or Interpolation.Bilinear or Interpolation.Lanczos))
            throw new NotSupportedException($"Image resize interpolation {interpolation}");
        byte[] output=new byte[checked(width*height*_channels)];
        if(interpolation==Interpolation.Nearest)
        {
            for(int y=0;y<height;y++)for(int x=0;x<width;x++)
                _data.AsSpan(((y*_height/height)*_width+(x*_width/width))*_channels,_channels)
                    .CopyTo(output.AsSpan((y*width+x)*_channels,_channels));
        }
        else
        {
            var horizontal=BuildKernels(_width,width,interpolation);
            var vertical=BuildKernels(_height,height,interpolation);
            var temp=new float[checked(_height*width*_channels)];
            for(int y=0;y<_height;y++)for(int x=0;x<width;x++)
            {
                var (start,weights,sum)=horizontal[x];
                int to=(y*width+x)*_channels,from=(y*_width+start)*_channels;
                for(int c=0;c<_channels;c++)
                {
                    float accum=0;
                    for(int t=0;t<weights.Length;t++)accum+=_data[from+t*_channels+c]*weights[t];
                    temp[to+c]=accum/sum;
                }
            }
            for(int y=0;y<height;y++)for(int x=0;x<width;x++)
            {
                var (start,weights,sum)=vertical[y];
                int to=(y*width+x)*_channels,from=(start*width+x)*_channels;
                for(int c=0;c<_channels;c++)
                {
                    float accum=0;
                    for(int t=0;t<weights.Length;t++)accum+=temp[from+t*width*_channels+c]*weights[t];
                    output[to+c]=(byte)Math.Clamp((int)MathF.Round(accum/sum),0,255);
                }
            }
        }
        _data=output;_width=width;_height=height;
    }
    private static (int Start,float[] Weights,float Sum)[] BuildKernels(int source,int target,Interpolation mode)
    {
        var kernels=new (int,float[],float)[target];
        float ratio=(float)source/target;
        float spread=Math.Max(ratio,1);
        int reach=(int)(3*spread);
        for(int i=0;i<target;i++)
        {
            float center=(i+.5f)*ratio;
            if(mode==Interpolation.Bilinear)
            {
                float a=Math.Clamp(center-.5f,0,source-1);
                int left=(int)a;
                kernels[i]=left==source-1?(left,[1],1):(left,[1-(a-left),a-left],1);
                continue;
            }
            int first=Math.Max(0,(int)center-reach+1),last=Math.Min(source-1,(int)center+reach);
            float[] kernel=new float[last-first+1];
            float sum=0;
            for(int k=0;k<kernel.Length;k++)
            {
                float x=(first+k+.5f-center)/spread;
                kernel[k]=MathF.Abs(x)>=3?0:Sinc(x)*Sinc(x/3);
                sum+=kernel[k];
            }
            kernels[i]=(first,kernel,sum);
        }
        return kernels;
    }
    private static float Sinc(float x)=>MathF.Abs(x)<1e-7f?1:MathF.Sin(MathF.PI*x)/(MathF.PI*x);
}
