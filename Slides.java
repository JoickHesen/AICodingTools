import org.apache.poi.sl.usermodel.*;
import java.awt.*;
import java.awt.image.BufferedImage;
import java.io.*;
import javax.imageio.ImageIO;
import java.nio.file.*;
import java.util.Locale;
class Slides {
    public static void main(String[] args) throws Exception {
        try(var in=new BufferedInputStream(new FileInputStream(args[0]));
            var deck=SlideShowFactory.create(in)){
            var slides=deck.getSlides();
            int index=Integer.parseInt(args[1]);
            String q=args[2].toLowerCase(Locale.ROOT);
            if(!q.isEmpty()){
                boolean hit=false;
                for(int n=0;n<slides.size();n++){
                    int j=(index+n)%slides.size();
                    for(var shape:slides.get(j).getShapes()){
                        if(shape instanceof TextShape<?,?> t && t.getText().toLowerCase(Locale.ROOT).contains(q)){
                            index=j; hit=true;break;
                        }
                    }
                    if(hit)break;
                }
                if(!hit)throw new IOException("No matching slide");
            }
            Dimension size=deck.getPageSize();
            double scale=1800.0/Math.max(size.width,size.height);
            var image=new BufferedImage((int)(scale*size.width),(int)(scale*size.height),BufferedImage.TYPE_INT_RGB);
            var g=image.createGraphics();
            g.setColor(Color.WHITE);g.fillRect(0,0,image.getWidth(),image.getHeight());
            g.scale(scale,scale);
            g.setRenderingHint(RenderingHints.KEY_ANTIALIASING,RenderingHints.VALUE_ANTIALIAS_ON);
            g.setRenderingHint(RenderingHints.KEY_TEXT_ANTIALIASING,RenderingHints.VALUE_TEXT_ANTIALIAS_ON);
            slides.get(index).draw(g);
            g.dispose();
            ImageIO.write(image,"png",new File("slide.png"));
            Files.writeString(Path.of("pages"),slides.size()+" "+index);
        }
    }
}
